using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
var b=WebApplication.CreateBuilder(args);
b.Services.AddControllersWithViews(o=>o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
b.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o=>{o.LoginPath="/Home/Login";o.AccessDeniedPath="/Error/403";});
b.Services.AddAuthorization();
// Layers: controllers (HTTP) -> services (business rules) -> Db (ADO.NET data access).
b.Services.AddSingleton<Db>(); b.Services.AddSingleton<ConditionModel>();
b.Services.AddSingleton<NotificationService>(); b.Services.AddSingleton<PaymentService>(); b.Services.AddSingleton<RequestService>();
b.Services.AddSingleton<AccountService>(); b.Services.AddSingleton<ReviewService>(); b.Services.AddSingleton<ReportService>();
b.Services.AddHostedService<ReminderWorker>();
// All pages keep their /Home/... address and views stay in Views/Home after the split into one controller per feature.
b.Services.Configure<Microsoft.AspNetCore.Mvc.Razor.RazorViewEngineOptions>(o => o.ViewLocationFormats.Add("/Views/Home/{0}.cshtml"));
var app=b.Build();

// Create/seed the database. If LocalDB is not running, start it once and retry, with a clear message if it still fails.
var db=app.Services.GetRequiredService<Db>();
try{db.Initialize();}
catch(SqlException e) when(app.Configuration.GetConnectionString("Default")!.Contains("localdb",StringComparison.OrdinalIgnoreCase)){
  app.Logger.LogWarning("Database not reachable ({Message}). Starting LocalDB and retrying...",e.Message);
  try{using var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sqllocaldb","start MSSQLLocalDB"){UseShellExecute=false,CreateNoWindow=true});p?.WaitForExit(30000);}catch(Exception){}
  try{db.Initialize();}
  catch(SqlException e2){app.Logger.LogCritical("Cannot connect to SQL Server LocalDB: {Message}\nFix: run 'sqllocaldb start MSSQLLocalDB' in a terminal, or check ConnectionStrings:Default in appsettings.json.",e2.Message);return;}
}

// Friendly error pages instead of crashes: unhandled exceptions are logged and show /Error; 404/403/400 show the same page.
app.UseExceptionHandler("/Error");
app.UseStatusCodePagesWithReExecute("/Error/{0}");
app.UseStaticFiles();app.UseRouting();app.UseAuthentication();app.UseAuthorization();app.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}");app.Run();
