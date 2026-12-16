using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Date-wise and shop-wise reports for owners (own shops) and admins (all shops), with a CSV download.</summary>
[Authorize(Roles = "Owner,Admin")]
public class ReportsController(Db db, ReportService reports, PaymentService payments) : AppController
{
    public const int PageSize = 15;

    public IActionResult Reports(string? from, string? to, int? shop, int page = 1)
    {
        payments.RunChecks();
        var (f, error) = ReportService.Parse(from, to, shop);
        if (f.ShopId != null && !OwnsShop(f.ShopId.Value)) return Back("/Home/Reports", "Choose one of the shops in the list.");
        var overdueTotal = reports.OverdueCount(U, R, f);
        var pages = Math.Max(1, (int)Math.Ceiling(overdueTotal / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        ViewBag.Filter = f; ViewBag.FilterError = error;
        ViewBag.Shops = db.Query("SELECT Id,Name FROM Shops WHERE @p1='Admin' OR OwnerId=@p0 ORDER BY Name", U, R);
        ViewBag.Totals = reports.Totals(U, R, f);
        ViewBag.ByShop = reports.ByShop(U, R, f);
        ViewBag.ByDay = reports.ByDay(U, R, f);
        ViewBag.Top = reports.TopProducts(U, R, f);
        ViewBag.Overdue = reports.Overdue(U, R, f, page, PageSize);
        ViewBag.OverdueTotal = overdueTotal; ViewBag.Page = page; ViewBag.Pages = pages;
        return View();
    }

    public IActionResult ReportCsv(string? from, string? to, int? shop)
    {
        var (f, _) = ReportService.Parse(from, to, shop);
        if (f.ShopId != null && !OwnsShop(f.ShopId.Value)) return Forbid();
        var sb = new StringBuilder("Receipt,Date,Shop,Customer,Product,Order,Installment,Amount (PKR)\r\n");
        static string Csv(object? v)
        {
            var s = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;   // stop spreadsheets treating text as a formula
            return s.Contains(',') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        foreach (var r in reports.Receipts(U, R, f))
            sb.Append(string.Join(",", Csv(r["Receipt"].ToString()![..8].ToUpper()), Csv(((DateTime)r["CreatedAt"]).ToString("yyyy-MM-dd HH:mm")), Csv(r["Shop"]), Csv(r["Customer"]), Csv(r["Product"]),
                Csv(r["OrderId"]), Csv(Convert.ToInt32(r["Number"]) == 0 ? "Down payment" : "Month " + r["Number"]), Csv(((decimal)r["Amount"]).ToString("0.00", CultureInfo.InvariantCulture)))).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"installease-collections-{f.From:yyyy-MM-dd}-to-{f.To:yyyy-MM-dd}.csv");
    }

    bool OwnsShop(int id) => db.One("SELECT 1 x FROM Shops WHERE Id=@p0 AND (@p2='Admin' OR OwnerId=@p1)", id, U, R) != null;
}
