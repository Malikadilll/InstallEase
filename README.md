# InstallEase — local development prototype

## Windows / Visual Studio 2022
Install Visual Studio 2022 17.8+ with ASP.NET and web development workload, .NET 8 SDK, and SQL Server Express LocalDB (Individual components). Extract the ZIP, open InstallEase.sln, restore NuGet packages, select InstallEase launch profile, press F5. The first run creates InstallEase in (localdb)\MSSQLLocalDB and seeds accounts. If LocalDB is stopped, run `sqllocaldb start MSSQLLocalDB` in Developer PowerShell. Trust the development HTTPS certificate if prompted. Change appsettings.json for another SQL Server instance.

Demo accounts: admin@demo.local, owner@demo.local, customer@demo.local; all use Demo@12345. Local demonstration only; remove seed credentials before deployment.

Demo: customer creates address (latitude/longitude manually), applies to seeded laptop; owner approves request; customer and owner open schedules & cash; owner records payment, customer confirms. Admin can void. For owner product creation use shop ID and category ID from admin screens. Generic management forms use numeric foreign keys and SQL-compatible values (True/False for bits).

## Coverage and limitations
17 SQL tables; generic management screens for categories, pricing rules, shops, users, products, installment rules, condition assessments, customer profiles, addresses, support tickets, notifications. Some use soft deletion or restricted creation. Request approval and schedule creation are transactional; cash record/confirmation/dispute/void implemented. Reviews and agent conversations are schema only. No trained model, Gemini, map widget, image uploads, email/reset, automated reminders, delivery/completion workflow, reporting exports, full pricing engine or full proposal validation. Condition grade is manual, not AI. No claim of full 15-entity CRUD coverage. SQL uses parameterized commands, not stored procedures. This is a development prototype, not production-ready; build and runtime have not been tested because .NET SDK and Windows LocalDB are unavailable in the authoring environment. Check role access, input validation, payment transitions and concurrency before deployment.

## Code structure (layers)
- `Controllers/` — HTTP only, one controller per feature (Account, Catalog, Manage, Requests, Payments, Condition, Reviews, Notifications, Reports). All pages keep their `/Home/...` addresses.
- `Services/` — business rules: `InstallmentCalculator` (plan maths), `RequestService` (apply/approve), `PaymentService` (cash, order status, overdue + reminders), `NotificationService`, `ReviewService`, `ReportService`, `AccountService` (registration, password reset), `ReminderWorker` (runs the reminder check every 30 minutes).
- `Data/Db.cs` — ADO.NET (`SqlConnection`/`SqlCommand`), parameterized SQL only. `Database/schema.sql` is safe to re-run and upgrades older databases.

## Tests
Start the app first (Visual Studio, F5), then:
```powershell
dotnet run --project tests\UnitTests          # 37 unit tests: installment maths + validation rules
py tests\validation_test.py                   # 115 checks: every form rejects bad input, as each role
py tests\feature_test.py                      # 103 checks: end-to-end flows of all features
```
The Python tests default to http://localhost:5182; pass another address as the first argument. They clean up the data they create.

## Demo notes
- Forgot password: there is no email server in this prototype, so in Development the reset link is shown on screen.
- Payments are cash, recorded by the shop and confirmed by the customer (Stripe was left out of scope).
