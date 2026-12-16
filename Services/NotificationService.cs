/// <summary>Creates in-app notifications: workflow updates, reminders and admin announcements.</summary>
public class NotificationService(Db db)
{
    public static readonly string[] Audiences = ["All", "Customers", "Owners"];

    // A notification with a RefKey is created at most once per user (e.g. one reminder per installment).
    const string Insert = "INSERT Notifications(UserId,Message,Link,RefKey) SELECT @p0,@p1,@p2,@p3 WHERE @p3 IS NULL OR NOT EXISTS(SELECT 1 FROM Notifications WHERE UserId=@p0 AND RefKey=@p3)";

    public void Notify(int userId, string message, string? link = null, string? refKey = null) =>
        db.Exec(Insert, userId, Trim(message), link, refKey);

    public void Notify(Db.Tx tx, int userId, string message, string? link = null, string? refKey = null) =>
        tx.Exec(Insert, userId, Trim(message), link, refKey);

    /// <summary>Notifies every active admin (e.g. about a disputed receipt).</summary>
    public void NotifyAdmins(Db.Tx tx, string message, string? link = null) =>
        tx.Exec("INSERT Notifications(UserId,Message,Link) SELECT Id,@p0,@p1 FROM Users WHERE Role='Admin' AND Active=1", Trim(message), link);

    public int Unread(int userId) => Convert.ToInt32(db.Scalar("SELECT COUNT(*) FROM Notifications WHERE UserId=@p0 AND IsRead=0", userId));

    public Outcome Announce(int adminId, string? audience, string? message)
    {
        message = (message ?? "").Trim();
        if (!Audiences.Contains(audience)) return Outcome.Fail("Choose who should receive the announcement.");
        if (message.Length < 5 || message.Length > 450) return Outcome.Fail("The announcement must be 5 to 450 characters.");
        var role = audience == "Customers" ? "Customer" : audience == "Owners" ? "Owner" : null;
        return db.InTransaction(tx =>
        {
            var n = tx.Exec("INSERT Notifications(UserId,Message,Link) SELECT Id,@p0,NULL FROM Users WHERE Active=1 AND Id<>@p1 AND (@p2 IS NULL OR Role=@p2)", "📢 " + message, adminId, role);
            tx.Exec("INSERT Announcements(CreatedBy,Audience,Message,Recipients) VALUES(@p0,@p1,@p2,@p3)", adminId, audience, message, n);
            return Outcome.Done($"Announcement sent to {n} user{(n == 1 ? "" : "s")}.");
        });
    }

    static string Trim(string m) => m.Length > 500 ? m[..497] + "..." : m;
}
