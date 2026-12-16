using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Product reviews: customers write them, owners read their products' reviews, admins moderate.</summary>
[Authorize]
public class ReviewsController(ReviewService reviews) : AppController
{
    public IActionResult Reviews()
    {
        ViewBag.Rows = reviews.ForRole(U, R);
        ViewBag.ToReview = R == "Customer" ? reviews.ToReview(U) : new();
        return View();
    }

    [HttpPost, Authorize(Roles = "Customer")]
    public IActionResult SaveReview(int id, string? rating, string? comment, string? returnUrl) =>
        Back(Return(returnUrl, $"/Home/Apply/{id}"), reviews.Save(U, id, rating, comment));

    [HttpPost]
    public IActionResult DeleteReview(int id, string? returnUrl) =>
        R == "Owner" ? Forbid() : Back(Return(returnUrl, "/Home/Reviews"), reviews.Delete(U, R, id));

    [HttpPost, Authorize(Roles = "Admin")]
    public IActionResult HideReview(int id) => Back("/Home/Reviews", reviews.ToggleHidden(id));
}
