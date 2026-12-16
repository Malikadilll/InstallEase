/// <summary>Installment requests: a customer applies, the shop approves or rejects, approval creates the order and schedule.</summary>
public class RequestService(Db db, NotificationService notes)
{
    public const string ProductSql = "SELECT p.*,s.Name Shop,s.Address ShopAddress,s.Phone ShopPhone,s.OwnerId,c.Name Category FROM Products p JOIN Shops s ON s.Id=p.ShopId LEFT JOIN Categories c ON c.Id=p.CategoryId WHERE p.Id=@p0 AND p.Active=1 AND s.Status='Approved' AND p.Stock>0";

    public PlanRule? Rule(object shopId, int months) =>
        db.One("SELECT TOP 1 DownPercent,MarkupPercent FROM InstallmentRules WHERE ShopId=@p0 AND Months=@p1", shopId, months) is { } r
            ? new((decimal)r["DownPercent"], (decimal)r["MarkupPercent"]) : null;

    public Outcome Submit(int customerId, int productId, int months, int addressId)
    {
        var p = db.One(ProductSql, productId);
        if (p == null) return Outcome.Fail("This product isn't available any more.");
        var grade = p["Grade"].ToString();
        if (InstallmentCalculator.Check(grade, months) is { } err) return Outcome.Fail(err);
        if (db.One("SELECT Id FROM Addresses WHERE Id=@p0 AND UserId=@p1", addressId, customerId) == null) return Outcome.Fail("Choose one of your delivery addresses.");
        if (db.One("SELECT 1 x FROM InstallmentRequests WHERE UserId=@p0 AND ProductId=@p1 AND Status='Pending'", customerId, productId) != null)
            return Outcome.Fail("You already have a pending request for this product. Wait for the shop's answer or cancel it under Requests.");
        var plan = InstallmentCalculator.Calculate((decimal)p["Price"], grade, months, Rule(p["ShopId"], months));
        return db.InTransaction(tx =>
        {
            var id = Convert.ToInt32(tx.Scalar("INSERT InstallmentRequests(UserId,ProductId,AddressId,Months,DownPayment,Total) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4,@p5)",
                customerId, productId, addressId, months, plan.DownPayment, plan.Total));
            notes.Notify(tx, (int)p["OwnerId"], $"New installment request #{id}: {p["Name"]} over {months} months.", "/Home/Requests");
            return Outcome.Done("Request sent. The shop will review it shortly.");
        });
    }

    /// <summary>Owner approves/rejects a pending request in their shop; a customer cancels their own pending request.</summary>
    public Outcome Decide(int userId, string role, int requestId, string? decision, string? note)
    {
        if (role == "Admin" || !(role == "Owner" ? new[] { "Approved", "Rejected" } : new[] { "Cancelled" }).Contains(decision ?? "")) return Outcome.Fail("forbidden");
        note = (note ?? "").Trim();
        if (note.Length > 300) return Outcome.Fail("Keep the note under 300 characters.");
        if (decision == "Rejected" && note.Length < 5) return Outcome.Fail("Please give the customer a short reason for rejecting (at least 5 characters).");
        return db.InTransaction(tx =>
        {
            var r = tx.One("SELECT r.Id,r.UserId,r.ProductId,r.Months,r.DownPayment,r.Total,p.Name,s.OwnerId" + Scope.RequestJoin + "WHERE " + Scope.For(role) + " AND r.Id=@p1 AND r.Status='Pending'", userId, requestId);
            if (r == null) return Outcome.Fail("That request is no longer pending.");
            if (decision == "Approved")
            {
                if (tx.Exec("UPDATE Products SET Stock=Stock-1 WHERE Id=@p0 AND Stock>0", r["ProductId"]) != 1) return Outcome.Fail("This product is out of stock.");
                var orderId = Convert.ToInt32(tx.Scalar("INSERT Orders(RequestId) OUTPUT INSERTED.Id VALUES(@p0)", requestId));
                var payments = InstallmentCalculator.Split((decimal)r["DownPayment"], (decimal)r["Total"], (int)r["Months"]);
                for (int i = 0; i < payments.Count; i++)
                    tx.Exec("INSERT InstallmentSchedules(OrderId,Number,Amount,DueDate) VALUES(@p0,@p1,@p2,@p3)", orderId, i, payments[i], DateTime.Today.AddMonths(i));
            }
            tx.Exec("UPDATE InstallmentRequests SET Status=@p0,Note=@p1,DecidedAt=sysutcdatetime() WHERE Id=@p2", decision, note, requestId);
            var reason = note == "" ? "" : $" Note: {note}";
            if (decision == "Cancelled")
                notes.Notify(tx, (int)r["OwnerId"], $"The customer cancelled request #{requestId} ({r["Name"]}).", "/Home/Requests");
            else
                notes.Notify(tx, (int)r["UserId"], $"Your request #{requestId} for {r["Name"]} was {decision!.ToLower()}.{reason}", decision == "Approved" ? "/Home/Payments" : "/Home/Requests");
            return Outcome.Done(decision == "Approved" ? "Approved. The payment schedule has been created." : "Request " + decision!.ToLower() + ".");
        }, System.Data.IsolationLevel.Serializable);
    }
}
