using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Each user's notifications (read, mark read, delete) and admin announcements.</summary>
[Authorize]
public class NotificationsController(Db db, NotificationService notes, PaymentService payments) : AppController
{
    public const int PageSize = 20;

    public IActionResult Notifications(string? show, int page = 1)
    {
        payments.RunChecks();   // make sure due/overdue reminders are up to date
        var unreadOnly = show == "unread";
        var total = Convert.ToInt32(db.Scalar("SELECT COUNT(*) FROM Notifications WHERE UserId=@p0 AND (@p1=0 OR IsRead=0)", U, unreadOnly ? 1 : 0));
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        ViewBag.Rows = db.Query("SELECT * FROM Notifications WHERE UserId=@p0 AND (@p1=0 OR IsRead=0) ORDER BY Id DESC OFFSET @p2 ROWS FETCH NEXT @p3 ROWS ONLY", U, unreadOnly ? 1 : 0, (page - 1) * PageSize, PageSize);
        ViewBag.Unread = notes.Unread(U);
        ViewBag.UnreadOnly = unreadOnly; ViewBag.Page = page; ViewBag.Pages = pages; ViewBag.Total = total;
        if (R == "Admin") ViewBag.Announcements = db.Query("SELECT TOP 10 a.*,u.Name FROM Announcements a JOIN Users u ON u.Id=a.CreatedBy ORDER BY a.Id DESC");
        return View();
    }

    /// <summary>Marks one notification read and opens its link (only same-site links).</summary>
    [HttpPost]
    public IActionResult OpenNotification(int id)
    {
        var n = db.One("SELECT Link FROM Notifications WHERE Id=@p0 AND UserId=@p1", id, U);
        if (n == null) return NotFound();
        db.Exec("UPDATE Notifications SET IsRead=1 WHERE Id=@p0 AND UserId=@p1", id, U);
        return LocalRedirect(Return(n["Link"].ToString(), "/Home/Notifications"));
    }

    [HttpPost]
    public IActionResult ReadNotification(int id) =>
        db.Exec("UPDATE Notifications SET IsRead=1-IsRead WHERE Id=@p0 AND UserId=@p1", id, U) == 1
            ? LocalRedirect("/Home/Notifications") : Back("/Home/Notifications", "That notification doesn't exist.");

    [HttpPost]
    public IActionResult ReadAll()
    {
        var n = db.Exec("UPDATE Notifications SET IsRead=1 WHERE UserId=@p0 AND IsRead=0", U);
        return Back("/Home/Notifications", null, n == 0 ? "Everything was already read." : $"{n} notification{(n == 1 ? "" : "s")} marked as read.");
    }

    [HttpPost]
    public IActionResult DeleteNotification(int id) =>
        db.Exec("DELETE FROM Notifications WHERE Id=@p0 AND UserId=@p1", id, U) == 1
            ? Back("/Home/Notifications", null, "Notification deleted.") : Back("/Home/Notifications", "That notification doesn't exist.");

    [HttpPost]
    public IActionResult DeleteRead()
    {
        var n = db.Exec("DELETE FROM Notifications WHERE UserId=@p0 AND IsRead=1", U);
        return Back("/Home/Notifications", null, n == 0 ? "There were no read notifications to delete." : $"{n} read notification{(n == 1 ? "" : "s")} deleted.");
    }

    [HttpPost, Authorize(Roles = "Admin")]
    public IActionResult Announce(string? audience, string? message)
    {
        var result = notes.Announce(U, audience, message);
        if (!result.Ok) TempData["Draft"] = message;
        return Back("/Home/Notifications", result);
    }
}
