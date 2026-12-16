using System.Globalization;
using Microsoft.AspNetCore.Html;

/// <summary>Display helpers shared by the Razor views: labels, formatting, status badges and icons.</summary>
public static class Ui
{
    public record ModuleInfo(string Title, string Description, string Icon);
    public record FieldInfo(string Label, string Type = "text", string[]? Options = null, string? Step = null,
        bool Required = true, int? MinLength = null, int? MaxLength = null, decimal? Min = null, decimal? Max = null,
        string? Pattern = null, string? PatternHint = null, string? Hint = null);

    static readonly Dictionary<string, ModuleInfo> Modules = new()
    {
        ["Categories"] = new("Categories", "Product categories shown in the marketplace.", "tag"),
        ["PricingRules"] = new("Pricing rules", "Price factors per category and condition grade.", "percent"),
        ["Shops"] = new("Shops", "Store locations and their approval status.", "store"),
        ["Users"] = new("Users", "Accounts on the platform. Deactivate instead of deleting.", "users"),
        ["SupportTickets"] = new("Support tickets", "Questions and issues raised by users.", "lifebuoy"),
        ["Products"] = new("Products", "Items you sell on installments, with stock and condition.", "box"),
        ["InstallmentRules"] = new("Installment plans", "Down payment and markup for each plan length.", "calendar"),
        ["ConditionAssessments"] = new("Condition assessments", "Recorded A–D condition grades for used items.", "shield"),
        ["CustomerProfiles"] = new("My profile", "Identity and income details used to assess applications.", "user"),
        ["Addresses"] = new("Addresses", "Delivery addresses for your orders.", "pin"),
        ["Account"] = new("My account", "Your name and phone number. Your email is your sign-in and can't be changed here.", "user"),
    };

    public static ModuleInfo Module(string key) => Modules.TryGetValue(key, out var m) ? m : new(key, "", "grid");

    /// <summary>Pakistani mobile number: 03XX-XXXXXXX, 03XXXXXXXXX or +92 3XX XXXXXXX.</summary>
    public const string Phone = @"^(\+92[ -]?|0)3\d{2}[ -]?\d{7}$";

    public static FieldInfo Field(string module, string field) => field switch
    {
        "CategoryId" => new("Category", "lookup"),
        "ShopId" => new("Shop", "lookup"),
        "ProductId" => new("Product", "lookup"),
        "Grade" => new("Grade", "select", ["A", "B", "C", "D"], Hint: "A like new · B light wear · C visible wear · D damaged"),
        "Months" => new("Months", "select", ["3", "6", "9", "12"]),
        "ConditionType" => new("Condition", "select", ["New", "Used"], Hint: "New items are always grade A."),
        "Active" => new("Active", "bool"),
        "IsRead" => new("Read", "bool"),
        "Phone" => new("Phone", MaxLength: 16, Required: false, Pattern: Phone, PatternHint: "Use a Pakistani mobile number, like 0300-1234567 or +92 300 1234567.", Hint: "Optional, e.g. 0300-1234567"),
        "Status" when module == "Shops" => new("Status", "select", ["Pending", "Approved", "Inactive"]),
        "Status" => new("Status", "select", ["Open", "In progress", "Closed"]),
        "Name" => new(module == "Users" ? "Full name" : "Name", MaxLength: module == "Categories" ? 100 : 120, MinLength: 2),
        "Description" => new("Description", MaxLength: 500, Required: false),
        "Address" => new("Address", MaxLength: 300, MinLength: 5),
        "Subject" => new("Subject", MaxLength: 120, MinLength: 3),
        "Message" => new("Message", MaxLength: 500, MinLength: 5),
        "Reason" => new("Reason", MaxLength: 500, Required: false),
        "Occupation" => new("Occupation", MaxLength: 100, Required: false),
        "CNIC" => new("CNIC", MaxLength: 15, Pattern: @"^\d{5}-\d{7}-\d$", PatternHint: "Use the format 12345-1234567-1."),
        "Price" => new("Price (PKR)", "number", Step: "0.01", Min: 1, Max: 10_000_000),
        "Income" => new("Monthly income (PKR)", "number", Step: "0.01", Min: 0, Max: 100_000_000, Required: false),
        "Stock" => new("Stock", "number", Step: "1", Min: 0, Max: 10_000),
        "Factor" => new("Price factor", "number", Step: "0.01", Min: 0.1m, Max: 5, Hint: "Multiplier on the base price, e.g. 0.85"),
        "AgeFactor" => new("Age factor", "number", Step: "0.01", Min: 0, Max: 5),
        "DownPercent" => new("Down payment %", "number", Step: "0.01", Min: 0, Max: 90),
        "MarkupPercent" => new("Markup %", "number", Step: "0.01", Min: 0, Max: 100),
        "Latitude" => new("Latitude", "number", Step: "any", Min: -90, Max: 90, Required: false, Hint: "Optional, e.g. 33.6"),
        "Longitude" => new("Longitude", "number", Step: "any", Min: -180, Max: 180, Required: false, Hint: "Optional, e.g. 73.05"),
        _ => new(field),
    };

    /// <summary>
    /// Server-side check of one form value against the same rules the browser enforces.
    /// Returns an error message, or null and the value to store (DBNull for an empty optional field).
    /// </summary>
    public static string? Validate(string module, string field, string? raw, out object value)
    {
        var f = Field(module, field);
        var v = (raw ?? "").Trim();
        value = v;
        if (v == "")
        {
            value = DBNull.Value;
            return f.Required ? $"{f.Label} is required." : null;
        }
        switch (f.Type)
        {
            case "number":
                if (!decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return $"{f.Label} must be a number.";
                if (f.Step == "1" && d != decimal.Truncate(d)) return $"{f.Label} must be a whole number.";
                if (f.Step == "0.01" && d != Math.Round(d, 2)) return $"{f.Label} can have at most 2 decimal places.";
                if (f.Min is decimal min && d < min) return $"{f.Label} must be at least {min.ToString("#,0.##", CultureInfo.InvariantCulture)}.";
                if (f.Max is decimal max && d > max) return $"{f.Label} must be at most {max.ToString("#,0.##", CultureInfo.InvariantCulture)}.";
                value = d;
                return null;
            case "select":
                return f.Options!.Contains(v) ? null : $"{f.Label} must be one of: {string.Join(", ", f.Options!)}.";
            case "bool":
                return v is "True" or "False" ? null : $"Choose Yes or No for {f.Label.ToLower()}.";
            case "lookup":
                if (!int.TryParse(v, out var id) || id <= 0) return $"Choose a {f.Label.ToLower()}.";
                value = id;
                return null;   // existence/ownership is checked by the controller
            default:
                if (f.MinLength is int mn && v.Length < mn) return $"{f.Label} must be at least {mn} characters.";
                if (f.MaxLength is int mx && v.Length > mx) return $"{f.Label} can be at most {mx} characters.";
                if (f.Pattern != null && !System.Text.RegularExpressions.Regex.IsMatch(v, f.Pattern)) return f.PatternHint ?? $"{f.Label} isn't in the right format.";
                return null;
        }
    }

    public static string Money(object? v) =>
        decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var d)
            ? "PKR " + d.ToString("N0", CultureInfo.InvariantCulture) : "—";

    public static string Date(object? v) => v is DateTime d ? d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) : Convert.ToString(v) ?? "";

    /// <summary>Plain value for an input box: trims trailing zeros from decimals.</summary>
    public static string Value(object? v) => v switch
    {
        decimal d => d.ToString("0.######", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    public static string Tone(string? status) => status switch
    {
        "Approved" or "Paid" or "Confirmed" or "Open" or "Delivered" or "Completed" or "Visible" => "green",
        "Pending" or "Due" or "Partial" or "In progress" or "Awaiting delivery" => "amber",
        "Rejected" or "Overdue" or "Disputed" => "red",
        _ => "gray",
    };

    public static HtmlString Badge(string? text, string? tone = null) =>
        new($"<span class=\"badge {tone ?? Tone(text)}\">{System.Net.WebUtility.HtmlEncode(text)}</span>");

    public static HtmlString GradeBadge(string? grade) =>
        new($"<span class=\"grade g{System.Net.WebUtility.HtmlEncode(grade)}\" title=\"Condition grade\">{System.Net.WebUtility.HtmlEncode(grade)}</span>");

    /// <summary>Longest plan allowed for a condition grade (same rule the server enforces).</summary>
    public static int MaxMonths(string? grade) => InstallmentCalculator.MaxMonths(grade);

    /// <summary>"5 min ago", "yesterday", or a date for older times (input is UTC from the database).</summary>
    public static string Ago(object? v)
    {
        if (v is not DateTime d) return "";
        var t = DateTime.UtcNow - DateTime.SpecifyKind(d, DateTimeKind.Utc);
        return t.TotalMinutes < 1 ? "just now" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min ago" : t.TotalDays < 1 ? $"{(int)t.TotalHours} h ago"
            : t.TotalDays < 2 ? "yesterday" : t.TotalDays < 7 ? $"{(int)t.TotalDays} days ago" : Date(d);
    }

    /// <summary>Five stars, filled up to the (rounded) rating.</summary>
    public static HtmlString Stars(object? rating, int size = 15)
    {
        var r = rating is decimal d ? (double)d : rating is int i ? i : rating is double x ? x : 0;
        var full = (int)Math.Round(r);
        var sb = new System.Text.StringBuilder($"<span class=\"stars\" title=\"{r:0.#} out of 5\" aria-label=\"{r:0.#} out of 5 stars\">");
        for (int k = 1; k <= 5; k++) sb.Append($"<svg width=\"{size}\" height=\"{size}\" viewBox=\"0 0 24 24\" class=\"{(k <= full ? "on" : "off")}\" aria-hidden=\"true\"><path d=\"M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z\"/></svg>");
        return new(sb.Append("</span>").ToString());
    }

    static readonly Dictionary<string, string> Paths = new()
    {
        ["tag"] = "<path d=\"M12.6 2.6A2 2 0 0 0 11.2 2H4a2 2 0 0 0-2 2v7.2a2 2 0 0 0 .6 1.4l8.7 8.7a2.4 2.4 0 0 0 3.4 0l6.6-6.6a2.4 2.4 0 0 0 0-3.4z\"/><circle cx=\"7.5\" cy=\"7.5\" r=\"1.5\"/>",
        ["percent"] = "<line x1=\"19\" y1=\"5\" x2=\"5\" y2=\"19\"/><circle cx=\"6.5\" cy=\"6.5\" r=\"2.5\"/><circle cx=\"17.5\" cy=\"17.5\" r=\"2.5\"/>",
        ["store"] = "<path d=\"M3 9l1.5-5h15L21 9\"/><path d=\"M4 9v11h16V9\"/><path d=\"M3 9a3 3 0 0 0 6 0 3 3 0 0 0 6 0 3 3 0 0 0 6 0\"/><path d=\"M10 20v-5h4v5\"/>",
        ["users"] = "<path d=\"M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2\"/><circle cx=\"9\" cy=\"7\" r=\"4\"/><path d=\"M22 21v-2a4 4 0 0 0-3-3.9\"/><path d=\"M16 3.1a4 4 0 0 1 0 7.8\"/>",
        ["user"] = "<circle cx=\"12\" cy=\"8\" r=\"4\"/><path d=\"M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1\"/>",
        ["lifebuoy"] = "<circle cx=\"12\" cy=\"12\" r=\"10\"/><circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M4.9 4.9l4.3 4.3M14.8 14.8l4.3 4.3M14.8 9.2l4.3-4.3M4.9 19.1l4.3-4.3\"/>",
        ["box"] = "<path d=\"M21 8l-9-5-9 5 9 5 9-5z\"/><path d=\"M3 8v8l9 5 9-5V8\"/><path d=\"M12 13v8\"/>",
        ["calendar"] = "<rect x=\"3\" y=\"4\" width=\"18\" height=\"18\" rx=\"2\"/><path d=\"M16 2v4M8 2v4M3 10h18\"/>",
        ["shield"] = "<path d=\"M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z\"/><path d=\"M9 12l2 2 4-4\"/>",
        ["pin"] = "<path d=\"M20 10c0 6-8 12-8 12s-8-6-8-12a8 8 0 0 1 16 0z\"/><circle cx=\"12\" cy=\"10\" r=\"3\"/>",
        ["bell"] = "<path d=\"M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9\"/><path d=\"M10.3 21a1.9 1.9 0 0 0 3.4 0\"/>",
        ["grid"] = "<rect x=\"3\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"3\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/>",
        ["file"] = "<path d=\"M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z\"/><path d=\"M14 2v6h6M8 13h8M8 17h5\"/>",
        ["wallet"] = "<path d=\"M20 7H5a2 2 0 0 1 0-4h13v4\"/><path d=\"M3 5v14a2 2 0 0 0 2 2h15V7\"/><circle cx=\"16\" cy=\"14\" r=\"1.5\"/>",
        ["laptop"] = "<rect x=\"4\" y=\"4\" width=\"16\" height=\"11\" rx=\"1.5\"/><path d=\"M2 19h20\"/>",
        ["phone"] = "<rect x=\"6\" y=\"2\" width=\"12\" height=\"20\" rx=\"2\"/><path d=\"M11 18h2\"/>",
        ["sofa"] = "<path d=\"M4 11V8a3 3 0 0 1 3-3h10a3 3 0 0 1 3 3v3\"/><path d=\"M2 13a2 2 0 0 1 4 0v2h12v-2a2 2 0 0 1 4 0v5H2z\"/><path d=\"M4 18v2M20 18v2\"/>",
        ["plug"] = "<path d=\"M9 2v6M15 2v6M6 8h12v4a6 6 0 0 1-12 0z\"/><path d=\"M12 18v4\"/>",
        ["search"] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"M21 21l-4.3-4.3\"/>",
        ["arrow"] = "<path d=\"M5 12h14M13 6l6 6-6 6\"/>",
        ["check"] = "<path d=\"M20 6L9 17l-5-5\"/>",
        ["plus"] = "<path d=\"M12 5v14M5 12h14\"/>",
        ["logout"] = "<path d=\"M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4\"/><path d=\"M16 17l5-5-5-5M21 12H9\"/>",
        ["clock"] = "<circle cx=\"12\" cy=\"12\" r=\"10\"/><path d=\"M12 6v6l4 2\"/>",
        ["alert"] = "<circle cx=\"12\" cy=\"12\" r=\"10\"/><path d=\"M12 8v4M12 16h.01\"/>",
        ["star"] = "<path d=\"M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z\"/>",
        ["printer"] = "<path d=\"M6 9V2h12v7\"/><path d=\"M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2\"/><rect x=\"6\" y=\"14\" width=\"12\" height=\"8\"/>",
        ["chart"] = "<path d=\"M3 3v18h18\"/><path d=\"M7 15l4-4 3 3 5-6\"/>",
        ["key"] = "<circle cx=\"7.5\" cy=\"15.5\" r=\"4.5\"/><path d=\"M10.7 12.3L21 2M16 7l3 3M18 5l2 2\"/>",
        ["megaphone"] = "<path d=\"M3 11v2a1 1 0 0 0 1 1h3l5 4V6L7 10H4a1 1 0 0 0-1 1z\"/><path d=\"M16 8a5 5 0 0 1 0 8M19 5a9 9 0 0 1 0 14\"/>",
        ["truck"] = "<path d=\"M1 4h13v12H1zM14 9h4l3 3v4h-7\"/><circle cx=\"5.5\" cy=\"18.5\" r=\"2\"/><circle cx=\"17.5\" cy=\"18.5\" r=\"2\"/>",
        ["x"] = "<path d=\"M18 6L6 18M6 6l12 12\"/>",
        ["filter"] = "<path d=\"M22 3H2l8 9.5V19l4 2v-8.5z\"/>",
        ["trash"] = "<path d=\"M3 6h18M8 6V4h8v2M6 6l1 14h10l1-14\"/>",
    };

    public static HtmlString Icon(string name, int size = 20) =>
        new($"<svg class=\"icon\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">{(Paths.TryGetValue(name, out var p) ? p : Paths["grid"])}</svg>");

    public static string CategoryIcon(object? category) => Convert.ToString(category) switch
    {
        "Laptops" => "laptop",
        "Mobile phones" => "phone",
        "Furniture" => "sofa",
        "Appliances" => "plug",
        _ => "box",
    };
}
