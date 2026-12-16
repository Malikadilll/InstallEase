/// <summary>Who may see what: SQL conditions per role over the request/product/shop joins.</summary>
public static class Scope
{
    /// <summary>Request r, product p and shop s (and the order o and schedule i when present). @p0 is the user's id.</summary>
    public static string For(string role) => role == "Admin" ? "1=1" : role == "Owner" ? "s.OwnerId=@p0" : "r.UserId=@p0";

    public const string RequestJoin = " FROM InstallmentRequests r JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId ";
    public const string ScheduleJoin = " FROM InstallmentSchedules i JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId ";
}

/// <summary>
/// Cash payments, order status, overdue status and payment reminders.
/// Money-changing steps run in serializable transactions so two clicks can't record the same cash twice.
/// </summary>
public class PaymentService(Db db, NotificationService notes)
{
    public static readonly string[] OrderStatuses = ["Awaiting delivery", "Delivered", "Completed", "Cancelled"];
    public const int ReminderDays = 3;

    // Recomputes every live installment's status from its confirmed cash and due date.
    const string RefreshSql =
        "UPDATE i SET Status=CASE WHEN x.Paid>=i.Amount THEN 'Paid' WHEN x.Paid>0 THEN 'Partial' WHEN i.DueDate<CAST(GETDATE() AS date) THEN 'Overdue' ELSE 'Due' END " +
        "FROM InstallmentSchedules i CROSS APPLY(SELECT COALESCE(SUM(Amount),0) Paid FROM CashCollections WHERE ScheduleId=i.Id AND Status='Confirmed') x WHERE i.Status<>'Cancelled';" +
        // An order whose installments are all paid is complete; a completed order that lost a payment (receipt voided) goes back to delivered.
        "UPDATE o SET Status='Completed',UpdatedAt=sysutcdatetime() FROM Orders o WHERE o.Status IN('Awaiting delivery','Delivered') AND NOT EXISTS(SELECT 1 FROM InstallmentSchedules WHERE OrderId=o.Id AND Status<>'Paid');" +
        "UPDATE o SET Status='Delivered',UpdatedAt=sysutcdatetime() FROM Orders o WHERE o.Status='Completed' AND EXISTS(SELECT 1 FROM InstallmentSchedules WHERE OrderId=o.Id AND Status<>'Paid');";

    // Reminders before the due date and overdue alerts; RefKey makes each one appear only once per installment.
    const string ReminderSql =
        "INSERT Notifications(UserId,Message,Link,RefKey) SELECT r.UserId," +
        "CONCAT(N'Reminder: ',CASE WHEN i.Number=0 THEN N'down payment' ELSE CONCAT(N'installment ',i.Number) END,N' for ',p.Name,N' (PKR ',FORMAT(i.Amount-x.Paid,'N0'),N') is due on ',FORMAT(i.DueDate,'dd MMM yyyy'),N'.'),'/Home/Payments',CONCAT('due:',i.Id)" +
        Scope.ScheduleJoin + "CROSS APPLY(SELECT COALESCE(SUM(Amount),0) Paid FROM CashCollections WHERE ScheduleId=i.Id AND Status='Confirmed') x " +
        "WHERE i.Status IN('Due','Partial') AND o.Status<>'Cancelled' AND i.DueDate BETWEEN CAST(GETDATE() AS date) AND DATEADD(day,@p0,CAST(GETDATE() AS date)) " +
        "AND NOT EXISTS(SELECT 1 FROM Notifications n WHERE n.UserId=r.UserId AND n.RefKey=CONCAT('due:',i.Id));" +
        "INSERT Notifications(UserId,Message,Link,RefKey) SELECT u.Id," +
        "CONCAT(N'Overdue: ',CASE WHEN i.Number=0 THEN N'down payment' ELSE CONCAT(N'installment ',i.Number) END,N' for ',p.Name,N' was due on ',FORMAT(i.DueDate,'dd MMM yyyy'),CASE WHEN u.Id=s.OwnerId THEN CONCAT(N' (customer: ',c.Name,N')') ELSE N'' END,N'.'),'/Home/Payments',CONCAT('overdue:',i.Id)" +
        Scope.ScheduleJoin + "JOIN Users c ON c.Id=r.UserId JOIN Users u ON u.Id IN(r.UserId,s.OwnerId) " +
        "WHERE i.Status='Overdue' AND o.Status<>'Cancelled' AND NOT EXISTS(SELECT 1 FROM Notifications n WHERE n.UserId=u.Id AND n.RefKey=CONCAT('overdue:',i.Id));";

    /// <summary>Brings statuses up to date and sends due reminders and overdue alerts. Safe to call often.</summary>
    public void RunChecks()
    {
        db.Exec(RefreshSql);
        db.Exec(ReminderSql, ReminderDays);
    }

    /// <summary>Owner records cash received for one installment of an order in one of their shops.</summary>
    public Outcome Record(int ownerId, int scheduleId, string? amountText)
    {
        if (!decimal.TryParse(amountText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0)
            return Outcome.Fail("Enter an amount greater than zero.");
        if (amount != Math.Round(amount, 2)) return Outcome.Fail("The amount can have at most 2 decimal places (paisa).");
        return db.InTransaction(tx =>
        {
            var row = tx.One("SELECT i.Id,i.Number,i.Amount,o.Status OrderStatus,o.Id OrderId,r.UserId,p.Name,COALESCE((SELECT SUM(Amount) FROM CashCollections WHERE ScheduleId=i.Id AND Status<>'Void'),0) Recorded"
                + Scope.ScheduleJoin + "WHERE s.OwnerId=@p0 AND i.Id=@p1", ownerId, scheduleId);
            if (row == null) return Outcome.Fail("That installment doesn't exist or isn't yours.");
            if ((string)row["OrderStatus"] == "Cancelled") return Outcome.Fail("This order was cancelled, so no more cash can be recorded.");
            var outstanding = (decimal)row["Amount"] - (decimal)row["Recorded"];
            if (amount > outstanding) return Outcome.Fail($"That amount is more than what is still owed on this installment ({Ui.Money(outstanding)}).");
            tx.Exec("INSERT CashCollections(ScheduleId,Amount) VALUES(@p0,@p1)", scheduleId, amount);
            notes.Notify(tx, (int)row["UserId"], $"The shop recorded {Ui.Money(amount)} for {Label(row)} of {row["Name"]}. Please confirm you paid it.", "/Home/Payments");
            Refresh(tx);
            return Outcome.Done("Cash recorded. The customer will be asked to confirm it.");
        }, System.Data.IsolationLevel.Serializable);
    }

    /// <summary>Customer confirms or disputes a pending receipt; admin voids a receipt.</summary>
    public Outcome ChangeReceipt(int userId, string role, int receiptId, string? operation)
    {
        var allowed = role == "Customer" ? operation is "Confirmed" or "Disputed" : role == "Admin" && operation == "Void";
        if (!allowed) return Outcome.Fail("forbidden");
        return db.InTransaction(tx =>
        {
            var row = tx.One("SELECT c.Id,c.Amount,c.Status,i.Number,p.Name,r.UserId,s.OwnerId FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
                + Scope.For(role) + " AND c.Id=@p1", userId, receiptId);
            if (row == null) return Outcome.Fail("That receipt doesn't exist or isn't yours.");
            var status = (string)row["Status"];
            if (role == "Customer" && status != "Pending") return Outcome.Fail("That receipt can't be changed any more.");
            if (role == "Admin" && status == "Void") return Outcome.Fail("That receipt is already void.");
            tx.Exec("UPDATE CashCollections SET Status=@p0 WHERE Id=@p1", operation, receiptId);
            var what = $"{Ui.Money(row["Amount"])} for {Label(row)} of {row["Name"]}";
            if (operation == "Confirmed") notes.Notify(tx, (int)row["OwnerId"], $"Payment received: the customer confirmed {what}.", "/Home/Payments");
            if (operation == "Disputed")
            {
                notes.Notify(tx, (int)row["OwnerId"], $"The customer disputed the receipt of {what}. Please contact them.", "/Home/Payments");
                notes.NotifyAdmins(tx, $"Disputed receipt: {what}.", "/Home/Payments");
            }
            if (operation == "Void")
            {
                notes.Notify(tx, (int)row["UserId"], $"An admin voided the receipt of {what}.", "/Home/Payments");
                notes.Notify(tx, (int)row["OwnerId"], $"An admin voided the receipt of {what}.", "/Home/Payments");
            }
            Refresh(tx);
            return Outcome.Done("Receipt " + operation!.ToLower() + ".");
        }, System.Data.IsolationLevel.Serializable);
    }

    /// <summary>Owner marks an order delivered, or owner/admin cancels it (only before any payment was confirmed).</summary>
    public Outcome SetOrderStatus(int userId, string role, int orderId, string? status)
    {
        if (role == "Customer" || status is not ("Delivered" or "Cancelled") || (role == "Admin" && status != "Cancelled")) return Outcome.Fail("forbidden");
        return db.InTransaction(tx =>
        {
            var o = tx.One("SELECT o.Id,o.Status,r.UserId,r.ProductId,p.Name FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
                + Scope.For(role) + " AND o.Id=@p1", userId, orderId);
            if (o == null) return Outcome.Fail("That order doesn't exist or isn't yours.");
            var current = (string)o["Status"];
            if (status == "Delivered")
            {
                if (current != "Awaiting delivery") return Outcome.Fail($"This order is already {current.ToLower()}.");
                tx.Exec("UPDATE Orders SET Status='Delivered',UpdatedAt=sysutcdatetime() WHERE Id=@p0", orderId);
                notes.Notify(tx, (int)o["UserId"], $"Your order #{orderId} ({o["Name"]}) has been delivered.", "/Home/Payments");
                return Outcome.Done($"Order #{orderId} marked as delivered.");
            }
            if (current is "Cancelled" or "Completed") return Outcome.Fail($"This order is already {current.ToLower()}.");
            var confirmed = Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId WHERE i.OrderId=@p0 AND c.Status='Confirmed'", orderId));
            if (confirmed > 0) return Outcome.Fail("This order already has confirmed payments, so it can't be cancelled. Void the receipts first if they were a mistake.");
            tx.Exec("UPDATE Orders SET Status='Cancelled',UpdatedAt=sysutcdatetime() WHERE Id=@p0", orderId);
            tx.Exec("UPDATE InstallmentSchedules SET Status='Cancelled' WHERE OrderId=@p0", orderId);
            tx.Exec("UPDATE c SET Status='Void' FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId WHERE i.OrderId=@p0 AND c.Status<>'Void'", orderId);
            tx.Exec("UPDATE Products SET Stock=Stock+1 WHERE Id=@p0", o["ProductId"]);   // the reserved unit goes back on sale
            notes.Notify(tx, (int)o["UserId"], $"Your order #{orderId} ({o["Name"]}) was cancelled.", "/Home/Payments");
            return Outcome.Done($"Order #{orderId} cancelled and the item returned to stock.");
        }, System.Data.IsolationLevel.Serializable);
    }

    static void Refresh(Db.Tx tx) => tx.Exec(RefreshSql);

    static string Label(Dictionary<string, object> row) => Convert.ToInt32(row["Number"]) == 0 ? "the down payment" : "installment " + row["Number"];
}
