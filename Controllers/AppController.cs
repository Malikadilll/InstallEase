using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Base for all controllers. Every page keeps its /Home/... address (all views live in Views/Home),
/// so links and bookmarks didn't change when the single HomeController was split up by feature.
/// </summary>
[Route("Home/[action]/{id?}")]
public abstract class AppController : Controller
{
    /// <summary>Signed-in user's id.</summary>
    protected int U => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Signed-in user's role: Admin, Owner or Customer.</summary>
    protected string R => User.FindFirstValue(ClaimTypes.Role) ?? "";

    /// <summary>Shows the outcome as a green or red message on the next page.</summary>
    protected IActionResult Back(string path, IOutcome result)
    {
        if (result.Message == "forbidden") return Forbid();
        TempData[result.Ok ? "Ok" : "Error"] = result.Message;
        return LocalRedirect(path);
    }

    protected IActionResult Back(string path, string? error, string? ok = null)
    {
        if (error != null) TempData["Error"] = error;
        if (ok != null) TempData["Ok"] = ok;
        return LocalRedirect(path);
    }

    /// <summary>Same-site path to go back to after a form, or the fallback (never an outside site).</summary>
    protected string Return(string? returnUrl, string fallback) => Url.IsLocalUrl(returnUrl) ? returnUrl! : fallback;
}
