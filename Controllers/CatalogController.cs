using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Marketplace: browse, search, filter, sort and page through products; product page with plans and reviews.</summary>
public class CatalogController(Db db, RequestService requests, ReviewService reviews) : AppController
{
    public const int PageSize = 9;
    public record Filter(string Q, int? Cat, int? Shop, string? Cond, decimal? Min, decimal? Max, string Sort);
    public static readonly Dictionary<string, string> Sorts = new()
    {
        ["new"] = "Newest first",
        ["price_asc"] = "Price: low to high",
        ["price_desc"] = "Price: high to low",
        ["rating"] = "Best rated",
    };

    [Route("/"), Route("/Home"), Route("/Home/Index")]
    public IActionResult Index(string? q, int? cat, int? shop, string? cond, string? min, string? max, string? sort, int page = 1)
    {
        q = (q ?? "").Trim();
        if (q.Length > 100) q = q[..100];
        decimal? Num(string? s) => decimal.TryParse(s, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) && d >= 0 ? d : null;
        decimal? lo = Num(min), hi = Num(max);
        var notes = new List<string>();
        if ((min != null && min != "" && lo == null) || (max != null && max != "" && hi == null)) notes.Add("Prices must be positive numbers, so that part of the filter was ignored.");
        if (lo > hi) { (lo, hi) = (hi, lo); notes.Add("The minimum price was higher than the maximum, so they were swapped."); }
        if (cond is not ("New" or "Used")) cond = null;
        if (sort == null || !Sorts.ContainsKey(sort)) sort = "new";

        const string from = " FROM Products p JOIN Shops s ON s.Id=p.ShopId LEFT JOIN Categories c ON c.Id=p.CategoryId " +
            "OUTER APPLY(SELECT AVG(CAST(Rating AS decimal(4,2))) Rating,COUNT(*) Reviews FROM Reviews WHERE ProductId=p.Id AND Hidden=0) rv ";
        const string where = "WHERE p.Active=1 AND s.Status='Approved' AND p.Stock>0 AND (p.Name LIKE @p0 OR p.Description LIKE @p0 OR c.Name LIKE @p0) " +
            "AND (@p1 IS NULL OR p.CategoryId=@p1) AND (@p2 IS NULL OR p.ShopId=@p2) AND (@p3 IS NULL OR p.ConditionType=@p3) AND (@p4 IS NULL OR p.Price>=@p4) AND (@p5 IS NULL OR p.Price<=@p5) ";
        var like = "%" + q.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";   // search text is literal, not a pattern
        object?[] args = [like, cat > 0 ? cat : null, shop > 0 ? shop : null, cond, lo, hi];
        var total = Convert.ToInt32(db.Scalar("SELECT COUNT(*)" + from + where, args));
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var order = sort switch { "price_asc" => "p.Price,p.Id", "price_desc" => "p.Price DESC,p.Id", "rating" => "COALESCE(rv.Rating,0) DESC,rv.Reviews DESC,p.Id DESC", _ => "p.Id DESC" };
        ViewBag.Products = db.Query("SELECT p.*,s.Name Shop,c.Name Category,rv.Rating,rv.Reviews,(SELECT TOP 1 Path FROM ProductImages WHERE ProductId=p.Id ORDER BY Id) Photo"
            + from + where + "ORDER BY " + order + " OFFSET @p6 ROWS FETCH NEXT @p7 ROWS ONLY", [.. args, (page - 1) * PageSize, PageSize]);
        ViewBag.Categories = db.Query("SELECT Id,Name FROM Categories ORDER BY Name");
        ViewBag.Shops = db.Query("SELECT Id,Name FROM Shops WHERE Status='Approved' ORDER BY Name");
        ViewBag.Filter = new Filter(q, cat > 0 ? cat : null, shop > 0 ? shop : null, cond, lo, hi, sort);
        ViewBag.Query = q; ViewBag.Total = total; ViewBag.Page = page; ViewBag.Pages = pages; ViewBag.FilterNotes = notes;
        return View("Index");
    }

    [Authorize(Roles = "Customer")]
    public IActionResult Apply(int id)
    {
        var p = db.One(RequestService.ProductSql, id);
        if (p == null) return NotFound();
        ViewBag.Product = p;
        ViewBag.Addresses = db.Query("SELECT * FROM Addresses WHERE UserId=@p0", U);
        ViewBag.Rules = db.Query("SELECT Months,DownPercent,MarkupPercent FROM InstallmentRules WHERE ShopId=@p0", p["ShopId"]);
        ViewBag.Photos = db.Query("SELECT Path FROM ProductImages WHERE ProductId=@p0 ORDER BY Id", id);
        ViewBag.Assessment = db.One("SELECT TOP 1 Grade,AiGrade,AiConfidence,CreatedAt FROM ConditionAssessments WHERE ProductId=@p0 ORDER BY Id DESC", id);
        ViewBag.Reviews = reviews.ForProduct(id);
        ViewBag.CanReview = reviews.CanReview(U, id);
        ViewBag.MyReview = reviews.Mine(U, id);
        ViewBag.Pending = db.One("SELECT Id FROM InstallmentRequests WHERE UserId=@p0 AND ProductId=@p1 AND Status='Pending'", U, id);
        return View();
    }

    [Authorize(Roles = "Customer"), HttpPost]
    public IActionResult Apply(int id, int months, int addressId)
    {
        if (db.One(RequestService.ProductSql, id) == null) return NotFound();
        var result = requests.Submit(U, id, months, addressId);
        return Back(result.Ok ? "/Home/Requests" : $"/Home/Apply/{id}", result);
    }
}
