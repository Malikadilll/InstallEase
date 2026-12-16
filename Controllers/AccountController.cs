using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>Sign in, register, sign out, forgotten password and the error page.</summary>
public class AccountController(AccountService accounts, IWebHostEnvironment env, ILogger<AccountController> log) : AppController
{
    public IActionResult Login() => View();

    [HttpPost]
    public async Task<IActionResult> Login(string? email, string? password)
    {
        email = (email ?? "").Trim();
        ViewBag.Email = email;
        if (email == "" || string.IsNullOrEmpty(password)) { ViewBag.Error = "Enter your email and password."; return View(); }
        var a = accounts.SignIn(email, password);
        if (a == null) { ViewBag.Error = "That email and password don't match an active account."; return View(); }
        await HttpContext.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, a["Id"].ToString()!),
            new Claim(ClaimTypes.Name, a["Name"].ToString()!),
            new Claim(ClaimTypes.Role, a["Role"].ToString()!) }, "Cookies")));
        return Redirect("/Home/Dashboard");
    }

    public IActionResult Register() => View();

    [HttpPost]
    public IActionResult Register(string? name, string? email, string? phone, string? password, string? confirm, string? role)
    {
        var r = new AccountService.Registration((name ?? "").Trim(), (email ?? "").Trim().ToLowerInvariant(), (phone ?? "").Trim(), role ?? "");
        ViewBag.Name = r.Name; ViewBag.Email = r.Email; ViewBag.Phone = r.Phone; ViewBag.RoleChoice = role;
        var errors = accounts.Validate(r, password, confirm);
        if (errors.Count == 0)
        {
            try { accounts.Create(r, password!); }
            catch (Microsoft.Data.SqlClient.SqlException) { errors["email"] = "That email is already registered."; }
        }
        if (errors.Count > 0) { ViewBag.Errors = errors; ViewBag.Error = "Please fix the highlighted fields."; return View(); }
        TempData["Ok"] = "Account created. You can sign in now.";
        return Redirect("/Home/Login");
    }

    [HttpPost]
    public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(); return Redirect("/"); }

    public IActionResult ForgotPassword() => View();

    [HttpPost]
    public IActionResult ForgotPassword(string? email)
    {
        email = (email ?? "").Trim();
        ViewBag.Email = email;
        if (!System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[a-z]{2,}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            ViewBag.Error = "Enter the email address you signed up with.";
            return View();
        }
        var token = accounts.CreateResetToken(email);
        // Same answer whether or not the account exists, so nobody can use this page to find out who has an account.
        ViewBag.Sent = true;
        if (token != null)
        {
            var link = $"{Request.Scheme}://{Request.Host}/Home/ResetPassword?token={token}";
            log.LogInformation("Password reset link for {Email}: {Link}", email, link);
            // This prototype has no email server: in development the link is shown on screen instead of being emailed.
            if (env.IsDevelopment()) ViewBag.DevLink = link;
        }
        return View();
    }

    public IActionResult ResetPassword(string? token)
    {
        var r = accounts.FindReset(token);
        if (r == null) return Back("/Home/ForgotPassword", "This reset link is invalid, already used or expired. Ask for a new one.");
        ViewBag.Token = token; ViewBag.Email = r["Email"];
        return View();
    }

    [HttpPost]
    public IActionResult ResetPassword(string? token, string? password, string? confirm)
    {
        var result = accounts.Reset(token, password, confirm);
        if (result.Ok) return Back("/Home/Login", result);
        var r = accounts.FindReset(token);
        if (r == null) return Back("/Home/ForgotPassword", result);
        ViewBag.Token = token; ViewBag.Email = r["Email"]; ViewBag.Error = result.Message;
        return View();
    }

    [AllowAnonymous, IgnoreAntiforgeryToken, Route("/Error/{code:int?}")]
    public IActionResult Error(int? code) { ViewBag.Code = code ?? 500; Response.StatusCode = code ?? 500; return View(); }
}
