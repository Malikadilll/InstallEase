using System.Globalization;

/// <summary>Date-wise and shop-wise reports for shop owners (their shops) and admins (all shops).</summary>
public class ReportService(Db db)
{
    public record Filter(DateTime From, DateTime To, int? ShopId);

    /// <summary>Reads the filter from the query string; bad or missing values fall back to the last 30 days.</summary>
    public static (Filter Filter, string? Error) Parse(string? from, string? to, int? shop)
    {
        static DateTime? D(string? s) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var t = D(to) ?? DateTime.Today;
        var f = D(from) ?? t.AddDays(-29);
        string? error = null;
        if ((from != null && D(from) == null) || (to != null && D(to) == null)) error = "A date wasn't valid, so the default range is shown.";
        if (f > t) { error = "The start date was after the end date, so they were swapped."; (f, t) = (t, f); }
        if ((t - f).TotalDays > 3660) { error = "The range was limited to 10 years."; f = t.AddDays(-3660); }
        return (new(f, t, shop > 0 ? shop : null), error);
    }

    string Where(int userId, string role) => (role == "Admin" ? "1=1" : "s.OwnerId=@p0") + " AND (@p3 IS NULL OR s.Id=@p3)";
    object?[] Args(int userId, Filter f) => [userId, f.From, f.To.AddDays(1), f.ShopId];

    public Dictionary<string, object> Totals(int userId, string role, Filter f) => db.One(
        "SELECT (SELECT COUNT(*)" + Scope.RequestJoin + "WHERE " + Where(userId, role) + " AND r.CreatedAt>=@p1 AND r.CreatedAt<@p2) Requests," +
        "(SELECT COUNT(*)" + Scope.RequestJoin + "WHERE " + Where(userId, role) + " AND r.Status='Approved' AND r.DecidedAt>=@p1 AND r.DecidedAt<@p2) Approved," +
        "(SELECT COALESCE(SUM(r.Total),0)" + Scope.RequestJoin + "JOIN Orders o ON o.RequestId=r.Id WHERE " + Where(userId, role) + " AND o.Status<>'Cancelled' AND o.CreatedAt>=@p1 AND o.CreatedAt<@p2) Sales," +
        "(SELECT COALESCE(SUM(c.Amount),0) FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
            + Where(userId, role) + " AND c.Status='Confirmed' AND c.CreatedAt>=@p1 AND c.CreatedAt<@p2) Collected," +
        "(SELECT COALESCE(SUM(i.Amount-x.Paid),0)" + Scope.ScheduleJoin + "CROSS APPLY(SELECT COALESCE(SUM(Amount),0) Paid FROM CashCollections WHERE ScheduleId=i.Id AND Status='Confirmed') x WHERE "
            + Where(userId, role) + " AND i.Status='Overdue' AND o.Status<>'Cancelled' AND @p1=@p1 AND @p2=@p2) Overdue",
        Args(userId, f))!;

    public List<Dictionary<string, object>> ByShop(int userId, string role, Filter f) => db.Query(
        "SELECT s.Id,s.Name," +
        "(SELECT COUNT(*) FROM InstallmentRequests r JOIN Products p ON p.Id=r.ProductId WHERE p.ShopId=s.Id AND r.CreatedAt>=@p1 AND r.CreatedAt<@p2) Requests," +
        "(SELECT COUNT(*) FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId WHERE p.ShopId=s.Id AND o.Status<>'Cancelled' AND o.CreatedAt>=@p1 AND o.CreatedAt<@p2) Orders," +
        "(SELECT COALESCE(SUM(r.Total),0) FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId WHERE p.ShopId=s.Id AND o.Status<>'Cancelled' AND o.CreatedAt>=@p1 AND o.CreatedAt<@p2) Sales," +
        "(SELECT COALESCE(SUM(c.Amount),0) FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId WHERE p.ShopId=s.Id AND c.Status='Confirmed' AND c.CreatedAt>=@p1 AND c.CreatedAt<@p2) Collected " +
        "FROM Shops s WHERE " + Where(userId, role) + " ORDER BY s.Name", Args(userId, f));

    public List<Dictionary<string, object>> ByDay(int userId, string role, Filter f) => db.Query(
        "SELECT CAST(c.CreatedAt AS date) Day,COUNT(*) Receipts,SUM(c.Amount) Amount FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
        + Where(userId, role) + " AND c.Status='Confirmed' AND c.CreatedAt>=@p1 AND c.CreatedAt<@p2 GROUP BY CAST(c.CreatedAt AS date) ORDER BY Day DESC", Args(userId, f));

    /// <summary>Overdue installments right now (not limited by the date range), oldest first, one page at a time.</summary>
    public List<Dictionary<string, object>> Overdue(int userId, string role, Filter f, int page, int size) => db.Query(
        "SELECT i.Id,i.Number,i.DueDate,i.Amount-x.Paid Remaining,DATEDIFF(day,i.DueDate,CAST(GETDATE() AS date)) DaysLate,o.Id OrderId,p.Name Product,s.Name Shop,u.Name Customer,u.Phone"
        + Scope.ScheduleJoin + "JOIN Users u ON u.Id=r.UserId CROSS APPLY(SELECT COALESCE(SUM(Amount),0) Paid FROM CashCollections WHERE ScheduleId=i.Id AND Status='Confirmed') x WHERE "
        + Where(userId, role) + " AND i.Status='Overdue' AND o.Status<>'Cancelled' AND @p1=@p1 AND @p2=@p2 ORDER BY i.DueDate,i.Id OFFSET @p4 ROWS FETCH NEXT @p5 ROWS ONLY",
        [.. Args(userId, f), (page - 1) * size, size]);

    public int OverdueCount(int userId, string role, Filter f) => Convert.ToInt32(db.Scalar(
        "SELECT COUNT(*)" + Scope.ScheduleJoin + "WHERE " + Where(userId, role) + " AND i.Status='Overdue' AND o.Status<>'Cancelled' AND @p1=@p1 AND @p2=@p2", Args(userId, f)));

    public List<Dictionary<string, object>> TopProducts(int userId, string role, Filter f) => db.Query(
        "SELECT TOP 5 p.Name,s.Name Shop,COUNT(*) Orders,SUM(r.Total) Sales FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
        + Where(userId, role) + " AND o.Status<>'Cancelled' AND o.CreatedAt>=@p1 AND o.CreatedAt<@p2 GROUP BY p.Id,p.Name,s.Name ORDER BY Sales DESC", Args(userId, f));

    /// <summary>Confirmed cash receipts in the range, for the CSV download.</summary>
    public List<Dictionary<string, object>> Receipts(int userId, string role, Filter f) => db.Query(
        "SELECT c.Receipt,c.CreatedAt,s.Name Shop,u.Name Customer,p.Name Product,o.Id OrderId,i.Number,c.Amount FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Users u ON u.Id=r.UserId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE "
        + Where(userId, role) + " AND c.Status='Confirmed' AND c.CreatedAt>=@p1 AND c.CreatedAt<@p2 ORDER BY c.CreatedAt", Args(userId, f));
}
