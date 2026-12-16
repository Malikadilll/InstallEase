using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;

/// <summary>Accounts: registration rules, password checks and password-reset tokens.</summary>
public class AccountService(Db db)
{
    static readonly PasswordHasher<string> Hasher = new();
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromMinutes(30);

    public record Registration(string Name, string Email, string Phone, string Role);

    /// <summary>Returns per-field errors (empty when valid). Field keys match the form names.</summary>
    public Dictionary<string, string> Validate(Registration r, string? password, string? confirm)
    {
        var e = new Dictionary<string, string>();
        if (r.Name.Length < 2 || r.Name.Length > 120) e["name"] = "Enter your name (2 to 120 characters).";
        else if (!Regex.IsMatch(r.Name, @"^[\p{L} .'-]+$")) e["name"] = "Use letters, spaces, dots, hyphens and apostrophes only.";
        if (r.Email.Length > 200 || !Regex.IsMatch(r.Email, @"^[^@\s]+@[^@\s]+\.[a-z]{2,}$")) e["email"] = "Enter a valid email address, like name@example.com.";
        else if (db.One("SELECT 1 x FROM Users WHERE Email=@p0", r.Email) != null) e["email"] = "That email is already registered. Sign in instead.";
        if (!Regex.IsMatch(r.Phone, Ui.Phone)) e["phone"] = "Enter a Pakistani mobile number, like 0300-1234567.";
        if (PasswordProblem(password) is { } p) e["password"] = p;
        if (password != confirm) e["confirm"] = "The passwords don't match.";
        if (r.Role is not ("Customer" or "Owner")) e["role"] = "Choose an account type.";
        return e;
    }

    public static string? PasswordProblem(string? password) =>
        password == null || password.Length < 8 || password.Length > 100 ? "Use 8 to 100 characters."
        : !password.Any(char.IsLetter) || !password.Any(char.IsDigit) ? "Include at least one letter and one number."
        : null;

    public void Create(Registration r, string password) =>
        db.Exec("INSERT Users(Name,Email,Phone,PasswordHash,Role) VALUES(@p0,@p1,@p2,@p3,@p4)", r.Name, r.Email, NormalizePhone(r.Phone), Hasher.HashPassword(r.Email, password), r.Role);

    /// <summary>The active user with this email and password, or null.</summary>
    public Dictionary<string, object>? SignIn(string email, string password)
    {
        var u = db.One("SELECT * FROM Users WHERE Email=@p0 AND Active=1", email);
        return u != null && Hasher.VerifyHashedPassword((string)u["Email"], (string)u["PasswordHash"], password) != PasswordVerificationResult.Failed ? u : null;
    }

    /// <summary>Stores 0300-1234567 style numbers in one format.</summary>
    public static string NormalizePhone(string phone)
    {
        var digits = Regex.Replace(phone, @"\D", "");
        if (digits.StartsWith("92")) digits = "0" + digits[2..];
        return digits.Length == 11 ? digits[..4] + "-" + digits[4..] : phone.Trim();
    }

    /// <summary>
    /// Creates a single-use reset token for an active account and returns it (null if there is no such account).
    /// Only a SHA-256 hash of the token is stored, so a database leak doesn't reveal working links.
    /// </summary>
    public string? CreateResetToken(string email)
    {
        var u = db.One("SELECT Id FROM Users WHERE Email=@p0 AND Active=1", email);
        if (u == null) return null;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        db.Exec("UPDATE PasswordResets SET UsedAt=sysutcdatetime() WHERE UserId=@p0 AND UsedAt IS NULL", u["Id"]);   // older links stop working
        db.Exec("INSERT PasswordResets(UserId,TokenHash,ExpiresAt) VALUES(@p0,@p1,@p2)", u["Id"], Hash(token), DateTime.UtcNow.Add(ResetLifetime));
        return token;
    }

    /// <summary>The user a valid, unused, unexpired token belongs to.</summary>
    public Dictionary<string, object>? FindReset(string? token) =>
        string.IsNullOrEmpty(token) || token.Length != 64 ? null
        : db.One("SELECT pr.Id ResetId,u.Id,u.Email,u.Name FROM PasswordResets pr JOIN Users u ON u.Id=pr.UserId WHERE pr.TokenHash=@p0 AND pr.UsedAt IS NULL AND pr.ExpiresAt>sysutcdatetime() AND u.Active=1", Hash(token));

    public Outcome Reset(string? token, string? password, string? confirm)
    {
        var r = FindReset(token);
        if (r == null) return Outcome.Fail("This reset link is invalid, already used or expired. Ask for a new one.");
        if (PasswordProblem(password) is { } p) return Outcome.Fail(p);
        if (password != confirm) return Outcome.Fail("The passwords don't match.");
        return db.InTransaction(tx =>
        {
            // Mark the token used first; if two requests race, only one of them succeeds.
            if (tx.Exec("UPDATE PasswordResets SET UsedAt=sysutcdatetime() WHERE Id=@p0 AND UsedAt IS NULL", r["ResetId"]) != 1)
                return Outcome.Fail("This reset link was already used.");
            tx.Exec("UPDATE Users SET PasswordHash=@p0 WHERE Id=@p1", Hasher.HashPassword((string)r["Email"], password!), r["Id"]);
            return Outcome.Done("Password changed. Sign in with your new password.");
        });
    }

    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
