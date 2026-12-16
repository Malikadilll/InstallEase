using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Payment schedules, cash receipts, order status and printable receipts.</summary>
[Authorize]
public class PaymentsController(Db db, PaymentService payments) : AppController
{
    public IActionResult Payments()
    {
        payments.RunChecks();
        ViewBag.Rows = db.Query("SELECT i.Id,o.Id OrderId,o.Status OrderStatus,p.Name,u.Name Customer,u.Phone,s.Name Shop,i.Number,i.Amount,i.DueDate,i.Status," +
            "COALESCE((SELECT SUM(Amount) FROM CashCollections WHERE ScheduleId=i.Id AND Status='Confirmed'),0) Paid,COALESCE((SELECT SUM(Amount) FROM CashCollections WHERE ScheduleId=i.Id AND Status<>'Void'),0) Recorded"
            + Scope.ScheduleJoin + "JOIN Users u ON u.Id=r.UserId WHERE " + Scope.For(R) + " ORDER BY o.Id DESC,i.Number", U);
        ViewBag.Cash = db.Query("SELECT c.Id,c.ScheduleId,c.Amount,c.Receipt,c.Status,c.CreatedAt,p.Name,i.Number,o.Id OrderId FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
            + Scope.For(R) + " ORDER BY c.Id DESC", U);
        return View();
    }

    [HttpPost]
    public IActionResult Cash(int id, string? amount, string? operation) =>
        Back("/Home/Payments", R == "Owner" && operation == "Record" ? payments.Record(U, id, amount) : payments.ChangeReceipt(U, R, id, operation));

    [HttpPost]
    public IActionResult OrderStatus(int id, string? status) => Back("/Home/Payments", payments.SetOrderStatus(U, R, id, status));

    /// <summary>Printable receipt for one cash payment, visible to that order's customer, its shop owner and admins.</summary>
    public IActionResult Receipt(int id)
    {
        var c = db.One("SELECT c.Id,c.Amount,c.Receipt,c.Status,c.CreatedAt,i.Number,i.DueDate,i.Amount Due,o.Id OrderId,o.Status OrderStatus,r.Months,r.Total,r.DownPayment," +
            "p.Name Product,s.Name Shop,s.Address ShopAddress,s.Phone ShopPhone,u.Name Customer,u.Email CustomerEmail,u.Phone CustomerPhone," +
            "(SELECT COALESCE(SUM(c2.Amount),0) FROM CashCollections c2 JOIN InstallmentSchedules i2 ON i2.Id=c2.ScheduleId WHERE i2.OrderId=o.Id AND c2.Status='Confirmed') PaidToDate " +
            "FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Users u ON u.Id=r.UserId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
            + Scope.For(R) + " AND c.Id=@p1", U, id);
        if (c == null) return NotFound();
        ViewBag.Receipt = c;
        return View();
    }
}
