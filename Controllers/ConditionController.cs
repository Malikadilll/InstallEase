using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>AI condition check: owners upload photos of a used item, the model suggests an A-D grade, the owner confirms it.</summary>
[Authorize(Roles = "Owner")]
public class ConditionController(Db db, ConditionModel ai, IWebHostEnvironment env) : AppController
{
    // ---------- AI condition check (shop owners) ----------

    const int MaxPhotos = 8;
    const long MaxPhotoBytes = 8 * 1024 * 1024;

    Dictionary<string, object>? OwnedProduct(int id) => db.Query("SELECT p.*,s.Name Shop,c.Name Category FROM Products p JOIN Shops s ON s.Id=p.ShopId LEFT JOIN Categories c ON c.Id=p.CategoryId WHERE p.Id=@p0 AND s.OwnerId=@p1", id, U).FirstOrDefault();

    /// <summary>Overall AI suggestion for a product = average of its photos' grade probabilities.</summary>
    public record AiSummary(string Grade, double Confidence, double[] Probs, int Photos);

    static AiSummary? Summarize(List<Dictionary<string, object>> photos)
    {
        var graded = photos.Where(r => r["AiGrade"].ToString() != "").ToList();
        if (graded.Count == 0) return null;
        var probs = new[] { "PA", "PB", "PC", "PD" }.Select(k => graded.Average(r => (double)(decimal)r[k])).ToArray();
        var best = Array.IndexOf(probs, probs.Max());
        return new("ABCD"[best].ToString(), probs[best], probs, graded.Count);
    }

    /// <summary>Returns the file extension for a JPEG/PNG/WebP header, or null for anything else.</summary>
    static string? ImageKind(byte[] h) =>
        h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF ? ".jpg" :
        h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 ? ".png" :
        h.Length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P' ? ".webp" : null;

    string FullPath(string webPath) => Path.Combine(env.WebRootPath, webPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    public IActionResult Condition(int id)
    {
        var p = OwnedProduct(id);
        if (p == null) return NotFound();
        var photos = db.Query("SELECT * FROM ProductImages WHERE ProductId=@p0 ORDER BY Id", id);
        ViewBag.Product = p;
        ViewBag.Photos = photos;
        ViewBag.Summary = Summarize(photos);
        ViewBag.History = db.Query("SELECT TOP 5 * FROM ConditionAssessments WHERE ProductId=@p0 ORDER BY Id DESC", id);
        ViewBag.AiUnavailable = ai.Unavailable;
        ViewBag.MaxPhotos = MaxPhotos;
        return View();
    }

    /// <summary>Runs the model on photos and stores each photo's grade and probabilities. Returns an error message or null.</summary>
    async Task<string?> GradePhotos(List<Dictionary<string, object>> photos)
    {
        if (photos.Count == 0) return null;
        var (result, error) = await ai.GradeAsync(photos.Select(r => FullPath((string)r["Path"])));
        if (result == null) return error;
        var byPath = result.Images.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var r in photos)
            if (byPath.TryGetValue(FullPath((string)r["Path"]), out var img) && img.Prediction is { } pr)
                db.Exec("UPDATE ProductImages SET AiGrade=@p0,PA=@p1,PB=@p2,PC=@p3,PD=@p4 WHERE Id=@p5", pr.Grade, pr.Probs["A"], pr.Probs["B"], pr.Probs["C"], pr.Probs["D"], r["Id"]);
        var failed = result.Images.Count(i => i.Prediction == null);
        return failed > 0 ? $"{failed} photo(s) couldn't be read by the AI." : null;
    }

    [HttpPost, RequestSizeLimit(MaxPhotos * MaxPhotoBytes + 1_000_000)]
    public async Task<IActionResult> UploadPhotos(int id, List<IFormFile> photos)
    {
        if (OwnedProduct(id) == null) return NotFound();
        IActionResult Back() => LocalRedirect($"/Home/Condition/{id}");
        var existing = db.Query("SELECT COUNT(*) N FROM ProductImages WHERE ProductId=@p0", id).First()["N"];
        if (photos.Count == 0) { TempData["Error"] = "Choose at least one photo."; return Back(); }
        if ((int)existing + photos.Count > MaxPhotos) { TempData["Error"] = $"A product can have at most {MaxPhotos} photos."; return Back(); }
        var dir = Path.Combine(env.WebRootPath, "uploads", "products", id.ToString());
        Directory.CreateDirectory(dir);
        var saved = new List<Dictionary<string, object>>();
        foreach (var f in photos)
        {
            if (f.Length == 0 || f.Length > MaxPhotoBytes) { TempData["Error"] = $"“{f.FileName}” is empty or larger than 8 MB."; continue; }
            using var ms = new MemoryStream();
            await f.CopyToAsync(ms);
            var bytes = ms.ToArray();
            var ext = ImageKind(bytes);
            if (ext == null) { TempData["Error"] = $"“{f.FileName}” isn't a JPEG, PNG or WebP image."; continue; }
            var name = Guid.NewGuid().ToString("N") + ext;   // never reuse the uploaded file name
            await System.IO.File.WriteAllBytesAsync(Path.Combine(dir, name), bytes);
            var web = $"/uploads/products/{id}/{name}";
            var newId = db.Query("INSERT ProductImages(ProductId,Path) OUTPUT INSERTED.Id VALUES(@p0,@p1)", id, web).First()["Id"];
            saved.Add(new() { ["Id"] = newId, ["Path"] = web });
        }
        if (saved.Count > 0)
        {
            var err = await GradePhotos(saved);
            var summary = Summarize(db.Query("SELECT * FROM ProductImages WHERE ProductId=@p0", id));
            if (err != null) TempData["Error"] = err;
            TempData["Ok"] = $"{saved.Count} photo{(saved.Count == 1 ? "" : "s")} uploaded." + (summary != null ? $" AI suggests grade {summary.Grade} ({summary.Confidence:P0} confident)." : "");
        }
        return Back();
    }

    [HttpPost]
    public async Task<IActionResult> Regrade(int id)
    {
        if (OwnedProduct(id) == null) return NotFound();
        var err = await GradePhotos(db.Query("SELECT Id,Path FROM ProductImages WHERE ProductId=@p0", id));
        if (err != null) TempData["Error"] = err; else TempData["Ok"] = "Photos re-checked with the current AI model.";
        return LocalRedirect($"/Home/Condition/{id}");
    }

    [HttpPost]
    public IActionResult DeletePhoto(int id)
    {
        var photo = db.Query("SELECT i.* FROM ProductImages i JOIN Products p ON p.Id=i.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE i.Id=@p0 AND s.OwnerId=@p1", id, U).FirstOrDefault();
        if (photo == null) return NotFound();
        db.Exec("DELETE FROM ProductImages WHERE Id=@p0", id);
        var file = FullPath((string)photo["Path"]);
        if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
        TempData["Ok"] = "Photo removed.";
        return LocalRedirect($"/Home/Condition/{photo["ProductId"]}");
    }

    [HttpPost]
    public IActionResult ConfirmGrade(int id, string? grade, string? reason)
    {
        if (OwnedProduct(id) == null) return NotFound();
        if (grade is not ("A" or "B" or "C" or "D")) { TempData["Error"] = "Choose a grade from A to D."; return LocalRedirect($"/Home/Condition/{id}"); }
        if ((reason ?? "").Trim().Length > 500) { TempData["Error"] = "Keep the note under 500 characters."; return LocalRedirect($"/Home/Condition/{id}"); }
        var s = Summarize(db.Query("SELECT * FROM ProductImages WHERE ProductId=@p0", id));
        reason = string.IsNullOrWhiteSpace(reason)
            ? s == null ? "Graded manually (no AI result)." : s.Grade == grade ? $"Accepted AI suggestion from {s.Photos} photo(s)." : $"Owner changed AI suggestion {s.Grade} to {grade}."
            : reason.Trim();
        db.Exec("UPDATE Products SET Grade=@p0,ConditionType='Used' WHERE Id=@p1", grade, id);
        db.Exec("INSERT ConditionAssessments(ProductId,Grade,Reason,AiGrade,AiConfidence) VALUES(@p0,@p1,@p2,@p3,@p4)", id, grade, reason, (object?)s?.Grade ?? DBNull.Value, s == null ? DBNull.Value : Math.Round(s.Confidence, 4));
        TempData["Ok"] = $"Grade {grade} saved. Customers now see this item as used, grade {grade}" + (grade is "C" or "D" ? $", with plans up to {Ui.MaxMonths(grade)} months." : ".");
        return LocalRedirect($"/Home/Condition/{id}");
    }

}
