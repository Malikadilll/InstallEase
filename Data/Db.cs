using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

/// <summary>
/// Data layer: thin ADO.NET helper over SQL Server. Every query is parameterized (@p0, @p1, ...).
/// Rows come back as dictionaries, with database NULL turned into "".
/// </summary>
public class Db(IConfiguration config, IWebHostEnvironment env)
{
    public SqlConnection Open()
    {
        var c = new SqlConnection(config.GetConnectionString("Default"));
        c.Open();
        return c;
    }

    public static SqlCommand Command(SqlConnection c, string sql, object?[] args, SqlTransaction? tx = null)
    {
        var cmd = new SqlCommand(sql, c, tx);
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@p" + i, args[i] ?? DBNull.Value);
        return cmd;
    }

    public static List<Dictionary<string, object>> Read(SqlCommand cmd)
    {
        using var r = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object>>();
        while (r.Read())
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? "" : r.GetValue(i);
            rows.Add(d);
        }
        return rows;
    }

    public List<Dictionary<string, object>> Query(string sql, params object?[] args)
    {
        using var c = Open();
        using var cmd = Command(c, sql, args);
        return Read(cmd);
    }

    public Dictionary<string, object>? One(string sql, params object?[] args) => Query(sql, args).FirstOrDefault();

    public object? Scalar(string sql, params object?[] args)
    {
        using var c = Open();
        using var cmd = Command(c, sql, args);
        var v = cmd.ExecuteScalar();
        return v is DBNull ? null : v;
    }

    public int Exec(string sql, params object?[] args)
    {
        using var c = Open();
        using var cmd = Command(c, sql, args);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>Runs work inside one transaction; it commits only if the work returns true.</summary>
    public T InTransaction<T>(Func<Tx, T> work, System.Data.IsolationLevel level = System.Data.IsolationLevel.ReadCommitted) where T : IOutcome
    {
        using var c = Open();
        using var tx = c.BeginTransaction(level);
        var result = work(new Tx(c, tx));
        if (result.Ok) tx.Commit(); else tx.Rollback();
        return result;
    }

    /// <summary>A connection + transaction pair with the same helpers as Db.</summary>
    public sealed record Tx(SqlConnection C, SqlTransaction T)
    {
        public List<Dictionary<string, object>> Query(string sql, params object?[] a) { using var cmd = Command(C, sql, a, T); return Read(cmd); }
        public Dictionary<string, object>? One(string sql, params object?[] a) => Query(sql, a).FirstOrDefault();
        public object? Scalar(string sql, params object?[] a) { using var cmd = Command(C, sql, a, T); var v = cmd.ExecuteScalar(); return v is DBNull ? null : v; }
        public int Exec(string sql, params object?[] a) { using var cmd = Command(C, sql, a, T); return cmd.ExecuteNonQuery(); }
    }

    /// <summary>Creates the database if needed, applies schema.sql (idempotent) and seeds the demo accounts.</summary>
    public void Initialize()
    {
        var cs = new SqlConnectionStringBuilder(config.GetConnectionString("Default"));
        var name = cs.InitialCatalog;
        cs.InitialCatalog = "master";
        using (var c = new SqlConnection(cs.ConnectionString))
        {
            c.Open();
            // LocalDB keeps database files in the user profile. If the instance was reset but the files survived,
            // re-attach them instead of failing on "file already exists".
            var mdf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name + ".mdf");
            var ldf = Path.Combine(Path.GetDirectoryName(mdf)!, name + "_log.ldf");
            var attach = cs.DataSource.Contains("localdb", StringComparison.OrdinalIgnoreCase) && File.Exists(mdf) && File.Exists(ldf);
            using var cmd = Command(c,
                "IF DB_ID(@p0) IS NULL BEGIN DECLARE @s nvarchar(max)='CREATE DATABASE '+QUOTENAME(@p0);" +
                "IF @p1<>'' SET @s=@s+' ON (FILENAME='+QUOTENAME(@p1,'''')+'),(FILENAME='+QUOTENAME(@p2,'''')+') FOR ATTACH';EXEC(@s) END",
                [name, attach ? mdf : "", ldf]);
            cmd.ExecuteNonQuery();
            // LocalDB databases default to AUTO_CLOSE ON: the database shuts down whenever nobody is connected and the next
            // connection can fail with "Cannot open database". Keep it open instead.
            using var keepOpen = Command(c, "IF DATABASEPROPERTYEX(@p0,'IsAutoClose')=1 BEGIN DECLARE @s nvarchar(400)='ALTER DATABASE '+QUOTENAME(@p0)+' SET AUTO_CLOSE OFF';EXEC(@s) END", [name]);
            keepOpen.ExecuteNonQuery();
        }
        using (var c = Open())
        using (var cmd = Command(c, File.ReadAllText(Path.Combine(env.ContentRootPath, "Database", "schema.sql")), []))
            cmd.ExecuteNonQuery();

        foreach (var role in new[] { "Admin", "Owner", "Customer" })
        {
            var email = role.ToLower() + "@demo.local";
            if (Query("SELECT Id FROM Users WHERE Email=@p0", email).Count == 0)
                Exec("INSERT Users(Name,Email,PasswordHash,Role) VALUES(@p0,@p1,@p2,@p3)", role, email, new PasswordHasher<string>().HashPassword(email, "Demo@12345"), role);
        }
        Exec("IF NOT EXISTS(SELECT 1 FROM Shops) BEGIN " +
             "INSERT Shops(OwnerId,Name,Address,Latitude,Longitude,Status) SELECT Id,'Metro Electronics','Rawalpindi',33.60,73.05,'Approved' FROM Users WHERE Role='Owner'; " +
             "INSERT Products(ShopId,CategoryId,Name,Description,Price,Stock) SELECT TOP 1 s.Id,c.Id,'Laptop Pro 14','Everyday productivity laptop',180000,8 FROM Shops s CROSS JOIN Categories c WHERE c.Name='Laptops'; END");
        // Realistic shops, laptops and customer activity for demos (Data/DemoData.cs). Set "DemoData": false in appsettings.json to skip.
        if (config.GetValue("DemoData", true)) DemoData.Seed(this);
    }
}

/// <summary>Anything that reports success or failure with a message for the user.</summary>
public interface IOutcome { bool Ok { get; } string Message { get; } }

public record Outcome(bool Ok, string Message) : IOutcome
{
    public static Outcome Done(string m) => new(true, m);
    public static Outcome Fail(string m) => new(false, m);
}
