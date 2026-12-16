using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Installment requests: customers see theirs, owners review their shops' requests, admins see all.</summary>
[Authorize]
public class RequestsController(Db db, RequestService requests) : AppController
{
    public IActionResult Requests()
    {
        ViewBag.Rows = db.Query("SELECT r.Id,p.Id ProductId,p.Name,p.Price,p.Grade,p.ConditionType,r.Months,r.DownPayment,r.Total,r.Status,r.Note,r.CreatedAt,s.Name Shop,u.Name Customer,u.Phone,cp.CNIC,cp.Occupation,cp.Income,a.Address,o.Id OrderId"
            + Scope.RequestJoin + "JOIN Users u ON u.Id=r.UserId LEFT JOIN CustomerProfiles cp ON cp.UserId=r.UserId LEFT JOIN Addresses a ON a.Id=r.AddressId LEFT JOIN Orders o ON o.RequestId=r.Id WHERE "
            + Scope.For(R) + " ORDER BY CASE r.Status WHEN 'Pending' THEN 0 ELSE 1 END,r.Id DESC", U);
        return View();
    }

    [HttpPost]
    public IActionResult Decide(int id, string? decision, string? note) => Back("/Home/Requests", requests.Decide(U, R, id, decision, note));
}
