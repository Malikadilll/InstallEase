/// <summary>Product reviews: only customers who bought the product (an order that wasn't cancelled) may review it, once.</summary>
public class ReviewService(Db db, NotificationService notes)
{
    public bool CanReview(int customerId, int productId) =>
        db.One("SELECT 1 x FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId WHERE r.UserId=@p0 AND r.ProductId=@p1 AND o.Status<>'Cancelled'", customerId, productId) != null;

    public Dictionary<string, object>? Mine(int customerId, int productId) =>
        db.One("SELECT * FROM Reviews WHERE UserId=@p0 AND ProductId=@p1", customerId, productId);

    public List<Dictionary<string, object>> ForProduct(int productId) =>
        db.Query("SELECT rv.Id,rv.Rating,rv.Comment,rv.CreatedAt,rv.UserId,u.Name FROM Reviews rv JOIN Users u ON u.Id=rv.UserId WHERE rv.ProductId=@p0 AND rv.Hidden=0 ORDER BY rv.Id DESC", productId);

    /// <summary>Reviews a user may see on the Reviews page: a customer's own, an owner's products', or all for an admin.</summary>
    public List<Dictionary<string, object>> ForRole(int userId, string role) =>
        db.Query("SELECT rv.Id,rv.Rating,rv.Comment,rv.CreatedAt,rv.Hidden,rv.ProductId,p.Name Product,s.Name Shop,u.Name Customer FROM Reviews rv JOIN Products p ON p.Id=rv.ProductId JOIN Shops s ON s.Id=p.ShopId JOIN Users u ON u.Id=rv.UserId WHERE "
            + (role == "Admin" ? "1=1" : role == "Owner" ? "s.OwnerId=@p0" : "rv.UserId=@p0") + " ORDER BY rv.Id DESC", userId);

    /// <summary>Products a customer bought but hasn't reviewed yet.</summary>
    public List<Dictionary<string, object>> ToReview(int customerId) =>
        db.Query("SELECT DISTINCT p.Id,p.Name,s.Name Shop FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId JOIN Products p ON p.Id=r.ProductId JOIN Shops s ON s.Id=p.ShopId WHERE r.UserId=@p0 AND o.Status<>'Cancelled' AND NOT EXISTS(SELECT 1 FROM Reviews WHERE UserId=@p0 AND ProductId=p.Id)", customerId);

    public Outcome Save(int customerId, int productId, string? ratingText, string? comment)
    {
        comment = (comment ?? "").Trim();
        if (!int.TryParse(ratingText, out var rating) || rating < 1 || rating > 5) return Outcome.Fail("Choose a rating from 1 to 5 stars.");
        if (comment.Length < 5 || comment.Length > 500) return Outcome.Fail("Write a comment of 5 to 500 characters.");
        if (!CanReview(customerId, productId)) return Outcome.Fail("You can only review products you've bought on InstallEase.");
        var existing = Mine(customerId, productId);
        if (existing != null)
        {
            db.Exec("UPDATE Reviews SET Rating=@p0,Comment=@p1 WHERE Id=@p2", rating, comment, existing["Id"]);
            return Outcome.Done("Your review was updated.");
        }
        db.Exec("INSERT Reviews(UserId,ProductId,Rating,Comment) VALUES(@p0,@p1,@p2,@p3)", customerId, productId, rating, comment);
        var owner = db.One("SELECT s.OwnerId,p.Name FROM Products p JOIN Shops s ON s.Id=p.ShopId WHERE p.Id=@p0", productId)!;
        notes.Notify((int)owner["OwnerId"], $"New {rating}-star review for {owner["Name"]}.", "/Home/Reviews");
        return Outcome.Done("Thanks! Your review is published.");
    }

    /// <summary>A customer deletes their own review; an admin deletes any review.</summary>
    public Outcome Delete(int userId, string role, int reviewId) =>
        db.Exec("DELETE FROM Reviews WHERE Id=@p0" + (role == "Admin" ? "" : " AND UserId=@p1"), reviewId, userId) == 1
            ? Outcome.Done("Review deleted.") : Outcome.Fail("That review doesn't exist or isn't yours.");

    /// <summary>Admin hides an inappropriate review (or shows it again) without deleting it.</summary>
    public Outcome ToggleHidden(int reviewId) =>
        db.Exec("UPDATE Reviews SET Hidden=1-Hidden WHERE Id=@p0", reviewId) == 1
            ? Outcome.Done("Review visibility changed.") : Outcome.Fail("That review doesn't exist.");
}
