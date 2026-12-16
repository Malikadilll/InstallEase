"""Validation test for InstallEase: every form gets bad input as each role; each must be refused with a clear message
and the database must not change. Usage: start the app, then run  py tests\validation_test.py  (default http://localhost:5182)"""
import html as H
import http.cookiejar
import re
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5182"
PW = "Demo@12345"
results = []


def _find_server():
    """The LocalDB instance the web app uses. Packaged Python installs can get their own private LocalDB process, so look
    for running LocalDB named pipes (shared machine-wide) and pick the one that can open the InstallEase database."""
    import os
    try:
        pipes = [p for p in os.listdir("\\\\.\\pipe\\") if p.upper().startswith("LOCALDB#")]
    except OSError:
        pipes = []
    for p in pipes:
        name = "np:\\\\.\\pipe\\" + p
        r = subprocess.run(["sqlcmd", "-S", name, "-E", "-d", "InstallEase", "-b", "-h", "-1", "-Q", "SET NOCOUNT ON;SELECT 1"], capture_output=True, text=True)
        if r.returncode == 0:
            return name
    return r"(localdb)\MSSQLLocalDB"


SERVER = _find_server()


def sql(q):
    for attempt in range(3):   # LocalDB occasionally drops a connection; try again before giving up
        p = subprocess.run(["sqlcmd", "-S", SERVER, "-E", "-d", "InstallEase", "-W", "-h", "-1", "-b", "-I", "-Q", "SET NOCOUNT ON;" + q],
                           capture_output=True, text=True)
        if p.returncode == 0:
            return [l.strip() for l in p.stdout.splitlines() if l.strip()]
    raise RuntimeError("sqlcmd failed: " + (p.stdout + p.stderr).strip())


TABLES = ["Users", "Categories", "PricingRules", "Shops", "Products", "InstallmentRules", "ConditionAssessments", "CustomerProfiles",
          "Addresses", "SupportTickets", "InstallmentRequests", "Orders", "InstallmentSchedules", "CashCollections", "ProductImages"]


def set_aside(table, where, cols):
    """Temporarily remove an existing row (e.g. a seeded demo plan) so the 'add' test can run; returns a function that puts it back unchanged."""
    rows = sql(f"SELECT CONCAT_WS(N'|',{','.join('ISNULL(CONVERT(nvarchar(400),' + c + '),N\'NULL\')' for c in ['Id'] + cols)}) FROM {table} WHERE {where}")
    if not rows:
        return lambda: None
    vals = rows[0].split("|")
    sql(f"DELETE FROM {table} WHERE {where}")
    def restore():
        literal = ",".join("NULL" if v == "NULL" else "N'" + v.replace("'", "''") + "'" for v in vals)
        sql(f"SET IDENTITY_INSERT {table} ON; INSERT {table}(Id,{','.join(cols)}) VALUES({literal}); SET IDENTITY_INSERT {table} OFF")
    return restore


def snapshot():
    # Row count plus a checksum of every table, so any change (insert, update, delete) is noticed.
    return sql(";".join(f"SELECT '{t}',COUNT(*),CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM {t}" for t in TABLES))


class Client:
    def __init__(self):
        self.op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def get(self, path):
        try:
            r = self.op.open(BASE + path, timeout=60)
            return r.status, r.read().decode("utf-8", "replace")
        except urllib.error.HTTPError as e:
            return e.code, e.read().decode("utf-8", "replace")

    def post(self, path, data, page):
        _, h = self.get(page)
        m = re.search(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"', h)
        body = urllib.parse.urlencode(dict(data, __RequestVerificationToken=m.group(1) if m else ""), doseq=True).encode()
        try:
            r = self.op.open(BASE + path, body, timeout=60)
            return r.status, H.unescape(r.read().decode("utf-8", "replace"))
        except urllib.error.HTTPError as e:
            return e.code, H.unescape(e.read().decode("utf-8", "replace"))


def login(email):
    c = Client()
    c.post("/Home/Login", {"email": email, "password": PW}, "/Home/Login")
    return c


def expect(label, got, want_status=200, want_text=None, unchanged=True, before=None):
    status, page = got
    ok = status == want_status and (want_text is None or want_text.lower() in page.lower())
    if unchanged and before is not None and snapshot() != before:
        ok = False
        label += "  [DATABASE CHANGED]"
    shown = re.search(r'class="alert (?:error|ok)"[^>]*>.*?<span>(.*?)</span>', page, re.S)
    msg = re.sub(r"<[^>]+>", "", shown.group(1)).strip() if shown else (re.search(r'class="field-error">(.*?)<', page).group(1) if 'field-error' in page else "")
    results.append((ok, label, status, msg))
    print(("PASS " if ok else "FAIL ") + f"{label} -> {status} {msg[:110]}")


def bad(c, label, path, data, page, want_text, status=200):
    before = snapshot()
    expect(label, c.post(path, data, page), status, want_text, True, before)


# ---------------- Anonymous: register / login ----------------
a = Client()
reg = {"name": "Test User", "email": "new.user@example.com", "password": "abc12345", "confirm": "abc12345", "role": "Customer"}
R = "/Home/Register"
bad(a, "Register: empty form", R, {}, R, "Enter your name")
bad(a, "Register: name with digits", R, dict(reg, name="Ali123"), R, "letters, spaces")
bad(a, "Register: one-letter name", R, dict(reg, name="A"), R, "2 to 120")
bad(a, "Register: bad email", R, dict(reg, email="not-an-email"), R, "valid email")
bad(a, "Register: email without domain end", R, dict(reg, email="a@b"), R, "valid email")
bad(a, "Register: existing email (different case)", R, dict(reg, email="OWNER@demo.local"), R, "already registered")
bad(a, "Register: short password", R, dict(reg, password="ab1", confirm="ab1"), R, "8 to 100")
bad(a, "Register: password without a number", R, dict(reg, password="abcdefgh", confirm="abcdefgh"), R, "letter and one number")
bad(a, "Register: passwords don't match", R, dict(reg, confirm="abc12346"), R, "don't match")
bad(a, "Register: role Admin (tampered)", R, dict(reg, role="Admin"), R, "account type")
bad(a, "Login: empty", "/Home/Login", {}, "/Home/Login", "Enter your email and password")
bad(a, "Login: wrong password", "/Home/Login", {"email": "owner@demo.local", "password": "nope"}, "/Home/Login", "don't match")
bad(a, "Login: unknown email", "/Home/Login", {"email": "ghost@demo.local", "password": PW}, "/Home/Login", "don't match")
expect("Anonymous: dashboard needs sign-in", a.get("/Home/Dashboard"), 200, "Welcome back")
bad(a, "Anonymous: save is refused", "/Home/Save", {"module": "Categories", "Name": "Hack"}, "/Home/Login", "Welcome back")

# ---------------- Admin ----------------
ad = login("admin@demo.local")
S, M = "/Home/Save", "/Home/Manage/"
bad(ad, "Category: empty name", S, {"module": "Categories", "Name": "  "}, M + "Categories", "Name is required")
bad(ad, "Category: 1 character", S, {"module": "Categories", "Name": "X"}, M + "Categories", "at least 2")
bad(ad, "Category: 101 characters", S, {"module": "Categories", "Name": "x" * 101}, M + "Categories", "at most 100")
bad(ad, "Category: duplicate (other case)", S, {"module": "Categories", "Name": "laptops"}, M + "Categories", "already exists")
bad(ad, "Category: rename to existing", S, {"module": "Categories", "id": 2, "Name": "Laptops"}, M + "Categories", "already exists")
bad(ad, "Category: edit missing record", S, {"module": "Categories", "id": 99999, "Name": "Ghost"}, M + "Categories", "doesn't exist")
bad(ad, "Category: delete one in use", "/Home/Delete", {"module": "Categories", "id": 1}, M + "Categories", "used by another record")
bad(ad, "Category: delete missing record", "/Home/Delete", {"module": "Categories", "id": 99999}, M + "Categories", "doesn't exist")
pr = {"module": "PricingRules", "CategoryId": 1, "Grade": "B", "Factor": "0.85", "AgeFactor": "0.95"}
bad(ad, "Pricing: unknown category", S, dict(pr, CategoryId=999), M + "PricingRules", "category from the list")
bad(ad, "Pricing: grade Z", S, dict(pr, Grade="Z"), M + "PricingRules", "one of: A, B, C, D")
bad(ad, "Pricing: factor is text", S, dict(pr, Factor="abc"), M + "PricingRules", "must be a number")
bad(ad, "Pricing: factor 99", S, dict(pr, Factor="99"), M + "PricingRules", "at most 5")
bad(ad, "Pricing: factor negative", S, dict(pr, Factor="-1"), M + "PricingRules", "at least 0.1")
bad(ad, "Pricing: 3 decimals", S, dict(pr, Factor="0.855"), M + "PricingRules", "2 decimal places")
before = snapshot()
expect("Pricing: valid rule is added", ad.post(S, pr, M + "PricingRules"), 200, "Record added", unchanged=False)
bad(ad, "Pricing: same category + grade again", S, pr, M + "PricingRules", "already a pricing rule")
rid = sql("SELECT MAX(Id) FROM PricingRules")[0]
expect("Pricing: test rule removed", ad.post("/Home/Delete", {"module": "PricingRules", "id": rid}, M + "PricingRules"), 200, "Record removed", unchanged=False)
expect("Pricing: database back as before", (200, ""), 200, None, True, before)
bad(ad, "Users: deactivate myself via Save", S, {"module": "Users", "id": 1, "Name": "Admin", "Active": "False"}, M + "Users", "your own account")
bad(ad, "Users: deactivate myself via button", "/Home/Delete", {"module": "Users", "id": 1}, M + "Users", "your own account")
bad(ad, "Users: blank name", S, {"module": "Users", "id": 3, "Name": "", "Active": "True"}, M + "Users", "Full name is required")
bad(ad, "Users: Active = maybe", S, {"module": "Users", "id": 3, "Name": "Customer", "Active": "maybe"}, M + "Users", "Yes or No")
sh = {"module": "Shops", "id": 1, "Name": "Metro Electronics", "Address": "Rawalpindi", "Latitude": "33.6", "Longitude": "73.05", "Status": "Approved"}
bad(ad, "Shops: latitude 200", S, dict(sh, Latitude="200"), M + "Shops", "at most 90")
bad(ad, "Shops: only latitude given", S, dict(sh, Longitude=""), M + "Shops", "both latitude and longitude")
bad(ad, "Shops: status Hacked", S, dict(sh, Status="Hacked"), M + "Shops", "one of: Pending, Approved, Inactive")
bad(ad, "Shops: address too short", S, dict(sh, Address="ab"), M + "Shops", "at least 5")
bad(ad, "Admin can't create users here", S, {"module": "Users", "Name": "X", "Active": "True"}, M + "Users", None, 403)
bad(ad, "Unknown module", S, {"module": "Bogus"}, "/Home/Dashboard", None, 400)
bad(ad, "Admin can't decide requests", "/Home/Decide", {"id": 1, "decision": "Approved"}, "/Home/Requests", None, 403)
bad(ad, "Admin can't record cash", "/Home/Cash", {"id": 1, "amount": "10", "operation": "Record"}, "/Home/Payments", None, 403)
expect("Admin: owner pages are off limits", ad.get("/Home/Condition/1"), 403)

# ---------------- Owner ----------------
ow = login("owner@demo.local")
p = {"module": "Products", "ShopId": 1, "CategoryId": 1, "Name": "Test Phone", "Description": "", "Price": "50000", "Stock": "3", "ConditionType": "New", "Grade": "A"}
P = M + "Products"
bad(ow, "Product: price negative", S, dict(p, Price="-5"), P, "at least 1")
bad(ow, "Product: price zero", S, dict(p, Price="0"), P, "at least 1")
bad(ow, "Product: price 3 decimals", S, dict(p, Price="1.234"), P, "2 decimal places")
bad(ow, "Product: price is text", S, dict(p, Price="cheap"), P, "must be a number")
bad(ow, "Product: price 1 billion", S, dict(p, Price="1000000000"), P, "at most")
bad(ow, "Product: stock 1.5", S, dict(p, Stock="1.5"), P, "whole number")
bad(ow, "Product: stock negative", S, dict(p, Stock="-1"), P, "at least 0")
bad(ow, "Product: new item graded C", S, dict(p, Grade="C"), P, "must be grade A")
bad(ow, "Product: someone else's shop", S, dict(p, ShopId=999), P, "one of your shops")
bad(ow, "Product: no category", S, dict(p, CategoryId=""), P, "Category is required")
bad(ow, "Product: duplicate name in shop", S, dict(p, Name="Laptop Pro 14"), P, "already lists")
bad(ow, "Product: 121-char name", S, dict(p, Name="x" * 121), P, "at most 120")
bad(ow, "Product: 501-char description", S, dict(p, Description="x" * 501), P, "at most 500")
bad(ow, "Product: everything empty", S, {"module": "Products"}, P, "is required")
expect("Product: draft keeps typed values", ow.post(S, dict(p, Price="-5"), P), 200, 'value="Test Phone"')
ir = {"module": "InstallmentRules", "ShopId": 1, "Months": "6", "DownPercent": "20", "MarkupPercent": "8"}
I = M + "InstallmentRules"
bad(ow, "Plan: 7 months", S, dict(ir, Months="7"), I, "one of: 3, 6, 9, 12")
bad(ow, "Plan: 95% down", S, dict(ir, DownPercent="95"), I, "at most 90")
bad(ow, "Plan: markup -1", S, dict(ir, MarkupPercent="-1"), I, "at least 0")
put_back_rule = set_aside("InstallmentRules", "ShopId=1 AND Months=6", ["ShopId", "Months", "DownPercent", "MarkupPercent"])
before = snapshot()
expect("Plan: valid plan added", ow.post(S, ir, I), 200, "Record added", unchanged=False)
bad(ow, "Plan: same months twice", S, ir, I, "already has a 6-month plan")
pid = sql("SELECT MAX(Id) FROM InstallmentRules")[0]
expect("Plan: test plan removed", ow.post("/Home/Delete", {"module": "InstallmentRules", "id": pid}, I), 200, "Record removed", unchanged=False)
expect("Plan: database back as before", (200, ""), 200, None, True, before)
put_back_rule()
bad(ow, "Owner: edit admin's category (not allowed)", S, {"module": "Categories", "Name": "X"}, "/Home/Dashboard", None, 400)
bad(ow, "Owner: shop name duplicate", S, {"module": "Shops", "Name": "Metro Electronics", "Address": "Lahore Mall Road", "Latitude": "", "Longitude": ""}, M + "Shops", "already have a shop")
bad(ow, "Owner: assessment for unknown product", S, {"module": "ConditionAssessments", "ProductId": 999, "Grade": "A", "Reason": ""}, M + "ConditionAssessments", "one of your products")
C = "/Home/Condition/1"
bad(ow, "Grade: E", "/Home/ConfirmGrade/1", {"grade": "E"}, C, "A to D")
bad(ow, "Grade: note 600 chars", "/Home/ConfirmGrade/1", {"grade": "C", "reason": "x" * 600}, C, "under 500")
bad(ow, "Grade: product that isn't mine", "/Home/ConfirmGrade/999", {"grade": "A"}, C, None, 404)
bad(ow, "Photos: none chosen", "/Home/UploadPhotos/1", {}, C, "at least one photo")
bad(ow, "Photos: delete someone else's", "/Home/DeletePhoto", {"id": 99999}, C, None, 404)
Y = "/Home/Payments"
sched = sql("SELECT TOP 1 Id FROM InstallmentSchedules WHERE Status<>'Paid' ORDER BY Number")[0]
bad(ow, "Cash: amount is text", "/Home/Cash", {"id": sched, "amount": "abc", "operation": "Record"}, Y, "greater than zero")
bad(ow, "Cash: amount negative", "/Home/Cash", {"id": sched, "amount": "-5", "operation": "Record"}, Y, "greater than zero")
bad(ow, "Cash: amount zero", "/Home/Cash", {"id": sched, "amount": "0", "operation": "Record"}, Y, "greater than zero")
bad(ow, "Cash: 3 decimals", "/Home/Cash", {"id": sched, "amount": "10.555", "operation": "Record"}, Y, "2 decimal places")
bad(ow, "Cash: more than owed", "/Home/Cash", {"id": sched, "amount": "99999999", "operation": "Record"}, Y, "more than what is still owed")
bad(ow, "Cash: unknown installment", "/Home/Cash", {"id": 99999, "amount": "10", "operation": "Record"}, Y, "doesn't exist or isn't yours")
bad(ow, "Cash: owner tries to confirm receipt", "/Home/Cash", {"id": 1, "operation": "Confirmed"}, Y, None, 403)
bad(ow, "Owner can't apply for products", "/Home/Apply/1", {"months": 3, "addressId": 1}, "/", None, 403)

# ---------------- Customer ----------------
cu = login("customer@demo.local")
cp = {"module": "CustomerProfiles", "CNIC": "35202-1234567-1", "Occupation": "Teacher", "Income": "80000"}
CP = M + "CustomerProfiles"
bad(cu, "Profile: CNIC 123", S, dict(cp, CNIC="123"), CP, "12345-1234567-1")
bad(cu, "Profile: CNIC without dashes", S, dict(cp, CNIC="3520212345671"), CP, "12345-1234567-1")
bad(cu, "Profile: income negative", S, dict(cp, Income="-5"), CP, "at least 0")
put_back_profile = set_aside("CustomerProfiles", "UserId=3", ["UserId", "CNIC", "Occupation", "Income"])
before = snapshot()
expect("Profile: valid profile added", cu.post(S, cp, CP), 200, "Record added", unchanged=False)
bad(cu, "Profile: second profile", S, cp, CP, "already have a profile")
expect("Profile: add form hidden once it exists", cu.get(CP), 200, None)
if "Add new" in cu.get(CP)[1]:
    results.append((False, "Profile: add form still shown", 200, "")); print("FAIL add form still shown")
prof = sql("SELECT Id FROM CustomerProfiles WHERE UserId=3")[0]
expect("Profile: test profile removed", cu.post("/Home/Delete", {"module": "CustomerProfiles", "id": prof}, CP), 200, "Record removed", unchanged=False)
expect("Profile: database back as before", (200, ""), 200, None, True, before)
put_back_profile()
A = M + "Addresses"
bad(cu, "Address: empty", S, {"module": "Addresses", "Address": "", "Latitude": "", "Longitude": ""}, A, "Address is required")
bad(cu, "Address: 2 characters", S, {"module": "Addresses", "Address": "ab", "Latitude": "", "Longitude": ""}, A, "at least 5")
bad(cu, "Address: longitude 500", S, {"module": "Addresses", "Address": "House 1, Street 2", "Latitude": "33", "Longitude": "500"}, A, "at most 180")
bad(cu, "Address: someone else's address", S, {"module": "Addresses", "id": 99999, "Address": "House 1, Street 2", "Latitude": "", "Longitude": ""}, A, "doesn't exist")
T = M + "SupportTickets"
bad(cu, "Ticket: empty", S, {"module": "SupportTickets", "Subject": "", "Message": ""}, T, "Subject is required")
bad(cu, "Ticket: message 'hi'", S, {"module": "SupportTickets", "Subject": "Help", "Message": "hi"}, T, "at least 5")
bad(cu, "Customer: notifications can't be created", S, {"module": "Notifications", "IsRead": "True"}, "/Home/Notifications", None, 400)
bad(cu, "Customer: owner module refused", S, {"module": "Products"}, "/Home/Dashboard", None, 400)
expect("Customer: products page refused", cu.get("/Home/Manage/Products"), 403)
AP = "/Home/Apply/1"
addr = sql("SELECT TOP 1 Id FROM Addresses WHERE UserId=3")[0]
bad(cu, "Apply: 7 months", AP, {"months": 7, "addressId": addr}, AP, "3, 6, 9 or 12")
bad(cu, "Apply: 12 months on a grade C item", AP, {"months": 12, "addressId": addr}, AP, "at most 9 months")
bad(cu, "Apply: someone else's address", AP, {"months": 3, "addressId": 99999}, AP, "your delivery addresses")
bad(cu, "Apply: product that doesn't exist", "/Home/Apply/99999", {"months": 3, "addressId": addr}, AP, None, 404)
expect("Apply: valid request sent", cu.post(AP, {"months": 3, "addressId": addr}, AP), 200, "Request sent", unchanged=False)
bad(cu, "Apply: same product again while pending", AP, {"months": 3, "addressId": addr}, AP, "already have a pending request")
req = sql("SELECT MAX(Id) FROM InstallmentRequests")[0]
bad(ow, "Reject: without a reason", "/Home/Decide", {"id": req, "decision": "Rejected", "note": "  "}, "/Home/Requests", "short reason")
bad(ow, "Reject: 400-char note", "/Home/Decide", {"id": req, "decision": "Rejected", "note": "x" * 400}, "/Home/Requests", "under 300")
bad(ow, "Decide: made-up decision", "/Home/Decide", {"id": req, "decision": "Maybe"}, "/Home/Requests", None, 403)
bad(cu, "Customer can't approve own request", "/Home/Decide", {"id": req, "decision": "Approved"}, "/Home/Requests", None, 403)
expect("Customer cancels the test request", cu.post("/Home/Decide", {"id": req, "decision": "Cancelled", "note": ""}, "/Home/Requests"), 200, "cancelled", unchanged=False)
bad(ow, "Approve an already-cancelled request", "/Home/Decide", {"id": req, "decision": "Approved"}, "/Home/Requests", "no longer pending")
bad(cu, "Customer: void receipt (admin only)", "/Home/Cash", {"id": 1, "operation": "Void"}, Y, None, 403)
bad(cu, "Customer: re-confirm a confirmed receipt", "/Home/Cash", {"id": 1, "operation": "Disputed"}, Y, "can't be changed")

# Clean up the cancelled test request and its notification.
sql(f"DELETE FROM Notifications WHERE Message LIKE '%request #{req} %' OR Message LIKE '%request #{req}:%'; DELETE FROM InstallmentRequests WHERE Id={req} AND Status='Cancelled'")

fails = [r for r in results if not r[0]]
print(f"\n==== {len(results) - len(fails)} passed, {len(fails)} failed ====")
for f in fails:
    print("FAIL", f[1], f[2], f[3])
