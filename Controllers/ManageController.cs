using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

/// <summary>
/// Dashboard and the generic table editor ("modules") used for the simple CRUD screens:
/// categories, pricing rules, shops, users, products, plans, profiles, addresses, support tickets and the user's account.
/// </summary>
[Authorize]
public class ManageController(Db db, PaymentService payments, NotificationService notes) : AppController
{
    public const int PageSize = 20;

    /// <summary>Table, editable Fields, row Scope (@u = current user), extra insert column/value, how "delete" works, and read-only Show columns.</summary>
    record Spec(string Table, string Fields, string Scope, string InsertExtra = "", string ExtraValue = "", string Delete = "DELETE", string Show = "");

    Dictionary<string, Spec> Specs()
    {
        var specs = R switch
        {
            "Admin" => new Dictionary<string, Spec>
            {
                ["Categories"] = new("Categories", "Name", "1=1"),
                ["PricingRules"] = new("PricingRules", "CategoryId,Grade,Factor,AgeFactor", "1=1"),
                ["Shops"] = new("Shops", "Name,Address,Phone,Latitude,Longitude,Status", "1=1", Delete: "Status='Inactive'"),
                ["Users"] = new("Users", "Name,Phone,Active", "1=1", Delete: "Active=0", Show: "Email,Role"),
                ["SupportTickets"] = new("SupportTickets", "Subject,Message,Status", "1=1", Delete: "Status='Closed'"),
            },
            "Owner" => new()
            {
                ["Shops"] = new("Shops", "Name,Address,Phone,Latitude,Longitude", "OwnerId=@u", "OwnerId", "@u", "Status='Inactive'", Show: "Status"),
                ["Products"] = new("Products", "ShopId,CategoryId,Name,Description,Price,Stock,ConditionType,Grade", "ShopId IN(SELECT Id FROM Shops WHERE OwnerId=@u)", Delete: "Active=0"),
                ["InstallmentRules"] = new("InstallmentRules", "ShopId,Months,DownPercent,MarkupPercent", "ShopId IN(SELECT Id FROM Shops WHERE OwnerId=@u)"),
                ["ConditionAssessments"] = new("ConditionAssessments", "ProductId,Grade,Reason", "ProductId IN(SELECT p.Id FROM Products p JOIN Shops s ON s.Id=p.ShopId WHERE s.OwnerId=@u)"),
            },
            _ => new()
            {
                ["CustomerProfiles"] = new("CustomerProfiles", "CNIC,Occupation,Income", "UserId=@u", "UserId", "@u"),
                ["Addresses"] = new("Addresses", "Address,Latitude,Longitude", "UserId=@u", "UserId", "@u"),
                ["SupportTickets"] = new("SupportTickets", "Subject,Message", "UserId=@u", "UserId", "@u", "Status='Closed'", Show: "Status"),
            },
        };
        specs["Account"] = new("Users", "Name,Phone", "Id=@u", Delete: "", Show: "Email,Role");
        return specs;
    }

    bool CanCreate(string module) => !(R == "Admin" && module is "Users" or "Shops" or "SupportTickets") && module != "Account";

    /// <summary>Id/name choices for foreign-key fields, limited to what this user may use.</summary>
    Dictionary<string, List<Dictionary<string, object>>> Lookups(string[] fields)
    {
        var l = new Dictionary<string, List<Dictionary<string, object>>>();
        if (fields.Contains("CategoryId")) l["CategoryId"] = db.Query("SELECT Id,Name FROM Categories ORDER BY Name");
        if (fields.Contains("ShopId")) l["ShopId"] = db.Query("SELECT Id,Name FROM Shops WHERE OwnerId=@p0 ORDER BY Name", U);
        if (fields.Contains("ProductId")) l["ProductId"] = db.Query("SELECT p.Id,p.Name FROM Products p JOIN Shops s ON s.Id=p.ShopId WHERE s.OwnerId=@p0 ORDER BY p.Name", U);
        return l;
    }

    public IActionResult Dashboard()
    {
        payments.RunChecks();
        ViewBag.Modules = Specs().Keys.Where(k => k != "Account");
        ViewBag.Role = R;
        ViewBag.Stats = Stats();
        ViewBag.Unread = notes.Unread(U);
        return View();
    }

    public record Stat(string Label, string Value, string Icon, string Tone, string Link);

    List<Stat> Stats()
    {
        int N(string sql) => Convert.ToInt32(db.Scalar(sql, U));
        if (R == "Customer")
        {
            var next = db.One("SELECT TOP 1 i.Amount,i.DueDate" + Scope.ScheduleJoin + "WHERE r.UserId=@p0 AND i.Status NOT IN('Paid','Cancelled') ORDER BY i.DueDate", U);
            return [
                new("Pending requests", N("SELECT COUNT(*) FROM InstallmentRequests WHERE UserId=@p0 AND Status='Pending'").ToString(), "clock", "amber", "/Home/Requests"),
                new("Active orders", N("SELECT COUNT(*) FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId WHERE r.UserId=@p0 AND o.Status IN('Awaiting delivery','Delivered')").ToString(), "box", "indigo", "/Home/Payments"),
                new("Next payment", next == null ? "None due" : Ui.Money(next["Amount"]) + " · " + Ui.Date(next["DueDate"]), "wallet", "green", "/Home/Payments"),
                new("Overdue installments", N("SELECT COUNT(*)" + Scope.ScheduleJoin + "WHERE r.UserId=@p0 AND i.Status='Overdue'").ToString(), "alert", "red", "/Home/Payments"),
            ];
        }
        if (R == "Owner")
            return [
                new("Requests to review", N("SELECT COUNT(*)" + Scope.RequestJoin + "WHERE s.OwnerId=@p0 AND r.Status='Pending'").ToString(), "clock", "amber", "/Home/Requests"),
                new("Products listed", N("SELECT COUNT(*) FROM Products p JOIN Shops s ON s.Id=p.ShopId WHERE s.OwnerId=@p0 AND p.Active=1").ToString(), "box", "indigo", "/Home/Manage/Products"),
                new("Cash awaiting confirmation", N("SELECT COUNT(*) FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE s.OwnerId=@p0 AND c.Status='Pending'").ToString(), "wallet", "green", "/Home/Payments"),
                new("Overdue installments", N("SELECT COUNT(*)" + Scope.ScheduleJoin + "WHERE s.OwnerId=@p0 AND i.Status='Overdue'").ToString(), "alert", "red", "/Home/Reports"),
            ];
        return [
            new("Users", N("SELECT COUNT(*) FROM Users WHERE @p0=@p0").ToString(), "users", "indigo", "/Home/Manage/Users"),
            new("Shops awaiting approval", N("SELECT COUNT(*) FROM Shops WHERE Status='Pending' AND @p0=@p0").ToString(), "store", "amber", "/Home/Manage/Shops"),
            new("Overdue installments", N("SELECT COUNT(*) FROM InstallmentSchedules WHERE Status='Overdue' AND @p0=@p0").ToString(), "alert", "red", "/Home/Reports"),
            new("Confirmed cash collected", Ui.Money(db.Scalar("SELECT COALESCE(SUM(Amount),0) FROM CashCollections WHERE Status='Confirmed'")), "wallet", "green", "/Home/Reports"),
        ];
    }

    public IActionResult Manage(string? id, int page = 1)
    {
        if (string.IsNullOrEmpty(id)) return Redirect("/Home/Dashboard");
        if (!Specs().TryGetValue(id, out var s)) return Forbid();
        var fields = s.Fields.Split(',');
        var scope = s.Scope.Replace("@u", "@p0");
        var total = Convert.ToInt32(db.Scalar("SELECT COUNT(*) FROM " + s.Table + " WHERE " + scope, U));
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        ViewBag.Module = id;
        ViewBag.Fields = fields;
        ViewBag.Show = s.Show == "" ? Array.Empty<string>() : s.Show.Split(',');
        ViewBag.Lookups = Lookups(fields);
        ViewBag.Rows = db.Query("SELECT Id," + (s.Show == "" ? "" : s.Show + ",") + s.Fields + " FROM " + s.Table + " WHERE " + scope + " ORDER BY Id DESC OFFSET @p1 ROWS FETCH NEXT @p2 ROWS ONLY", U, (page - 1) * PageSize, PageSize);
        ViewBag.Total = total; ViewBag.Page = page; ViewBag.Pages = pages;
        // One profile per customer: hide "Add new" once it exists.
        ViewBag.CanCreate = CanCreate(id) && !(id == "CustomerProfiles" && total > 0);
        ViewBag.CanDelete = s.Delete != "";
        ViewBag.Draft = TempData["Draft"] is string d ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(d) : null;
        return View();
    }

    [HttpPost]
    public IActionResult Save(string? module, int id)
    {
        if (string.IsNullOrEmpty(module) || !Specs().TryGetValue(module, out var s)) return BadRequest("Unknown module");
        if (id < 0) return BadRequest();
        if (module == "Account") id = U;   // you can only edit your own account
        if (id == 0 && !CanCreate(module)) return Forbid();
        var fields = s.Fields.Split(',');
        var values = new object[fields.Length];
        var errors = new List<string>();
        for (int i = 0; i < fields.Length; i++)
            if (Ui.Validate(module, fields[i], Request.Form[fields[i]].ToString(), out values[i]) is { } e) errors.Add(e);
        object V(string f) => values[Array.IndexOf(fields, f)];
        if (errors.Count == 0) errors.AddRange(Rules(module, id, fields, V));
        if (fields.Contains("Phone") && V("Phone") is string phone) values[Array.IndexOf(fields, "Phone")] = AccountService.NormalizePhone(phone);
        var back = "/Home/Manage/" + module;

        IActionResult Done()
        {
            if (errors.Count == 0) return LocalRedirect(back);
            TempData["Error"] = (id == 0 || module == "Account" ? "" : $"Record #{id} not saved: ") + string.Join(" ", errors);
            // Put the typed values back into the add form so nothing has to be retyped.
            if (id == 0) TempData["Draft"] = System.Text.Json.JsonSerializer.Serialize(fields.ToDictionary(f => f, f => Request.Form[f].ToString()));
            return LocalRedirect(back);
        }
        if (errors.Count > 0) return Done();

        var oldShop = module == "Shops" && R == "Admin" ? db.One("SELECT OwnerId,Name,Status FROM Shops WHERE Id=@p0", id) : null;
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        try
        {
            var ps = fields.Select((f, i) => "@p" + i).ToArray();
            var sql = id == 0
                ? "INSERT " + s.Table + "(" + s.Fields + (s.InsertExtra == "" ? "" : "," + s.InsertExtra) + ") VALUES(" + string.Join(',', ps) + (s.ExtraValue == "" ? "" : "," + s.ExtraValue) + ")"
                : "UPDATE " + s.Table + " SET " + string.Join(',', fields.Select((f, i) => f + "=" + ps[i])) + " WHERE Id=@id AND " + s.Scope;
            using var cmd = Db.Command(c, sql, values, tx);
            cmd.Parameters.AddWithValue("@u", U);
            cmd.Parameters.AddWithValue("@id", id);
            if (cmd.ExecuteNonQuery() != 1) { errors.Add("That record doesn't exist or isn't yours."); return Done(); }
            tx.Commit();
            TempData["Ok"] = id == 0 ? "Record added." : module == "Account" ? "Your account was updated." : $"Record #{id} saved.";
        }
        catch (SqlException) { errors.Add("The database refused these values. Check them and try again."); return Done(); }

        // Tell the owner when an admin approves or deactivates their shop.
        if (oldShop != null && (string)V("Status") != oldShop["Status"].ToString())
            notes.Notify((int)oldShop["OwnerId"], (string)V("Status") == "Approved"
                ? $"Your shop “{oldShop["Name"]}” was approved. Its products are now visible in the marketplace."
                : $"Your shop “{oldShop["Name"]}” is now {((string)V("Status")).ToLower()}. Its products are hidden from the marketplace.", "/Home/Manage/Shops");
        return Done();
    }

    /// <summary>Checks that need the database: duplicates, ownership, and rules between fields.</summary>
    List<string> Rules(string module, int id, string[] fields, Func<string, object> v)
    {
        var e = new List<string>();
        bool Exists(string sql, params object[] a) => db.Query(sql, a).Count > 0;
        if (fields.Contains("CategoryId") && !Exists("SELECT 1 FROM Categories WHERE Id=@p0", v("CategoryId"))) e.Add("Choose a category from the list.");
        if (fields.Contains("ShopId") && !Exists("SELECT 1 FROM Shops WHERE Id=@p0 AND OwnerId=@p1", v("ShopId"), U)) e.Add("Choose one of your shops.");
        if (fields.Contains("ProductId") && !Exists("SELECT 1 FROM Products p JOIN Shops s ON s.Id=p.ShopId WHERE p.Id=@p0 AND s.OwnerId=@p1", v("ProductId"), U)) e.Add("Choose one of your products.");
        if (e.Count > 0) return e;
        switch (module)
        {
            case "Categories":
                if (Exists("SELECT 1 FROM Categories WHERE Name=@p0 AND Id<>@p1", v("Name"), id)) e.Add($"A category called “{v("Name")}” already exists.");
                break;
            case "PricingRules":
                if (Exists("SELECT 1 FROM PricingRules WHERE CategoryId=@p0 AND Grade=@p1 AND Id<>@p2", v("CategoryId"), v("Grade"), id)) e.Add($"There is already a pricing rule for this category and grade {v("Grade")}. Edit that one instead.");
                break;
            case "InstallmentRules":
                if (Exists("SELECT 1 FROM InstallmentRules WHERE ShopId=@p0 AND Months=@p1 AND Id<>@p2", v("ShopId"), int.Parse((string)v("Months")), id)) e.Add($"This shop already has a {v("Months")}-month plan. Edit that one instead.");
                break;
            case "Products":
                if ((string)v("ConditionType") == "New" && (string)v("Grade") != "A") e.Add("A new item must be grade A. Choose “Used” for grades B to D.");
                if (Exists("SELECT 1 FROM Products WHERE ShopId=@p0 AND Name=@p1 AND Active=1 AND Id<>@p2", v("ShopId"), v("Name"), id)) e.Add($"This shop already lists a product called “{v("Name")}”.");
                break;
            case "Shops" when R == "Owner":
                if (Exists("SELECT 1 FROM Shops WHERE OwnerId=@p0 AND Name=@p1 AND Id<>@p2", U, v("Name"), id)) e.Add($"You already have a shop called “{v("Name")}”.");
                break;
            case "Users":
                if (id == U && (string)v("Active") == "False") e.Add("You can't deactivate your own account.");
                break;
            case "Account":
                if (!System.Text.RegularExpressions.Regex.IsMatch((string)v("Name"), @"^[\p{L} .'-]+$")) e.Add("Use letters, spaces, dots, hyphens and apostrophes in your name.");
                break;
            case "CustomerProfiles":
                if (id == 0 && Exists("SELECT 1 FROM CustomerProfiles WHERE UserId=@p0", U)) e.Add("You already have a profile. Edit it in the table below.");
                if (Exists("SELECT 1 FROM CustomerProfiles WHERE CNIC=@p0 AND UserId<>@p1", v("CNIC"), U)) e.Add("That CNIC is already registered to another account.");
                break;
            case "SupportTickets" when R == "Customer" && id != 0:
                if (Exists("SELECT 1 FROM SupportTickets WHERE Id=@p0 AND Status='Closed'", id)) e.Add("This ticket is closed and can't be edited. Open a new one instead.");
                break;
        }
        if (fields.Contains("Latitude") && (v("Latitude") is DBNull) != (v("Longitude") is DBNull)) e.Add("Enter both latitude and longitude, or leave both empty.");
        return e;
    }

    [HttpPost]
    public IActionResult Delete(string? module, int id)
    {
        if (string.IsNullOrEmpty(module) || !Specs().TryGetValue(module, out var s)) return BadRequest("Unknown module");
        if (s.Delete == "") return Forbid();
        var back = "/Home/Manage/" + module;
        if (module == "Users" && id == U) return Back(back, "You can't deactivate your own account.");
        try
        {
            if (db.Query("SELECT Id FROM " + s.Table + " WHERE Id=@p0 AND " + s.Scope.Replace("@u", "@p1"), id, U).Count == 0) return Back(back, "That record doesn't exist or isn't yours.");
            db.Exec((s.Delete == "DELETE" ? "DELETE FROM " + s.Table : "UPDATE " + s.Table + " SET " + s.Delete) + " WHERE Id=@p0 AND " + s.Scope.Replace("@u", "@p1"), id, U);
            return Back(back, null, s.Delete == "DELETE" ? "Record removed." : "Record deactivated.");
        }
        catch (SqlException) { return Back(back, "This record is used by another record, so it can't be removed."); }
    }
}
