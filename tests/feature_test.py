"""End-to-end test of the proposal features: filters, notifications, reminders/overdue, reviews, order status,
receipts, reports + CSV, announcements, forgotten password and phone numbers. It creates its own test customer
and product and removes them at the end. Usage: start the app, then  py tests\\feature_test.py [base-url]"""
import html as H
import http.cookiejar
import random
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
    for _ in range(3):
        p = subprocess.run(["sqlcmd", "-S", SERVER, "-E", "-d", "InstallEase", "-W", "-h", "-1", "-b", "-I", "-Q", "SET NOCOUNT ON;" + q], capture_output=True, text=True)
        if p.returncode == 0:
            return [l.strip() for l in p.stdout.splitlines() if l.strip()]
    raise RuntimeError("sqlcmd failed: " + p.stdout + p.stderr)


class Client:
    def __init__(self):
        self.op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def get(self, path):
        try:
            r = self.op.open(BASE + path, timeout=60)
            return r.status, H.unescape(r.read().decode("utf-8", "replace"))
        except urllib.error.HTTPError as e:
            return e.code, H.unescape(e.read().decode("utf-8", "replace"))

    def post(self, path, data, page):
        _, h = self.get(page)
        m = re.search(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"', h)
        body = urllib.parse.urlencode(dict(data, __RequestVerificationToken=m.group(1) if m else "")).encode()
        try:
            r = self.op.open(BASE + path, body, timeout=60)
            return r.status, H.unescape(r.read().decode("utf-8", "replace"))
        except urllib.error.HTTPError as e:
            return e.code, H.unescape(e.read().decode("utf-8", "replace"))


def login(email, pw=PW):
    c = Client()
    c.post("/Home/Login", {"email": email, "password": pw}, "/Home/Login")
    return c


def check(label, ok, detail=""):
    results.append((ok, label))
    print(("PASS " if ok else "FAIL ") + label + ("" if ok else f"   <- {detail}"))


def has(label, got, text, status=200):
    s, page = got
    msg = re.search(r'class="alert (?:error|ok)"[^>]*>.*?<span>(.*?)</span>', page, re.S)
    check(label, s == status and text.lower() in page.lower(), f"status {s}, message: {re.sub('<[^>]+>', '', msg.group(1)) if msg else '-'}")
    return page


def unread_msgs(email):
    return sql(f"SELECT n.Message FROM Notifications n JOIN Users u ON u.Id=n.UserId WHERE u.Email='{email}' ORDER BY n.Id")


tag = str(random.randint(10000, 99999))
email = f"flow{tag}@example.com"
product = f"Flow Test Phone {tag}"
anon = Client()

try:
    # ---------- Registration with phone ----------
    reg = {"name": "Flow Buyer", "email": email, "phone": "0300-1234567", "password": "start1234", "confirm": "start1234", "role": "Customer"}
    has("Register refuses a landline-style phone", anon.post("/Home/Register", dict(reg, phone="051-1234567"), "/Home/Register"), "Pakistani mobile number")
    has("Register refuses a missing phone", anon.post("/Home/Register", dict(reg, phone=""), "/Home/Register"), "Pakistani mobile number")
    has("Register works with +92 format", anon.post("/Home/Register", dict(reg, phone="+92 300 1234567"), "/Home/Register"), "Account created")
    check("Phone stored in one format", sql(f"SELECT Phone FROM Users WHERE Email='{email}'") == ["0300-1234567"], sql(f"SELECT Phone FROM Users WHERE Email='{email}'"))
    cu = login(email, "start1234")
    ow, ad = login("owner@demo.local"), login("admin@demo.local")

    # ---------- Account page ----------
    has("Account: bad phone refused", cu.post("/Home/Save", {"module": "Account", "Name": "Flow Buyer", "Phone": "12345"}, "/Home/Manage/Account"), "Pakistani mobile number")
    has("Account: name with digits refused", cu.post("/Home/Save", {"module": "Account", "Name": "Flow 2", "Phone": ""}, "/Home/Manage/Account"), "letters")
    has("Account: update works", cu.post("/Home/Save", {"module": "Account", "Name": "Flow Buyer", "Phone": "03211234567"}, "/Home/Manage/Account"), "account was updated")
    has("Account: posting another user's id edits only your own", cu.post("/Home/Save", {"module": "Account", "id": 1, "Name": "Flow Buyer", "Phone": "03211234567"}, "/Home/Manage/Account"), "account was updated")
    check("Account: admin's name untouched", sql("SELECT Name FROM Users WHERE Id=1") == ["Admin"])
    has("Account: can't be deleted", cu.post("/Home/Delete", {"module": "Account", "id": 1}, "/Home/Manage/Account"), "", 403)

    # ---------- Setup: address + product ----------
    has("Customer adds an address", cu.post("/Home/Save", {"module": "Addresses", "Address": "House 7, Street 3, Saddar, Rawalpindi", "Latitude": "", "Longitude": ""}, "/Home/Manage/Addresses"), "Record added")
    addr = sql(f"SELECT a.Id FROM Addresses a JOIN Users u ON u.Id=a.UserId WHERE u.Email='{email}'")[0]
    has("Owner adds the test product", ow.post("/Home/Save", {"module": "Products", "ShopId": 1, "CategoryId": 2, "Name": product, "Description": "Test item", "Price": "60000", "Stock": "2", "ConditionType": "New", "Grade": "A"}, "/Home/Manage/Products"), "Record added")
    pid = sql(f"SELECT Id FROM Products WHERE Name='{product}'")[0]

    # ---------- Catalog filters ----------
    has("Search finds it", anon.get("/?q=" + urllib.parse.quote(product)), product)
    has("Category + max price filter finds it", anon.get("/?cat=2&max=70000"), product)
    check("Min price filter hides it", product not in anon.get("/?min=70000")[1])
    check("Shop filter for another shop hides it", product not in anon.get("/?shop=99999")[1])
    has("Price sort works", anon.get("/?sort=price_asc"), "Price: low to high")
    has("Swapped min/max is explained", anon.get("/?min=90000&max=10"), "were swapped")
    has("Bad price is explained", anon.get("/?min=abc"), "ignored")
    has("Page 99 shows the last page", anon.get("/?page=99"), "Discover products")
    has("Search text with % is literal", anon.get("/?q=%25%25"), "No products found")

    # ---------- Request -> notifications ----------
    has("Review refused before buying", cu.post(f"/Home/SaveReview/{pid}", {"rating": 5, "comment": "Great phone!"}, f"/Home/Apply/{pid}"), "only review products you've bought")
    has("Customer applies", cu.post(f"/Home/Apply/{pid}", {"months": 3, "addressId": addr}, f"/Home/Apply/{pid}"), "Request sent")
    req = sql(f"SELECT MAX(Id) FROM InstallmentRequests WHERE ProductId={pid}")[0]
    has("Owner is notified of the request", ow.get("/Home/Notifications"), f"New installment request #{req}")
    has("Owner sees customer details", ow.get("/Home/Requests"), "0321-1234567")
    has("Owner approves", ow.post("/Home/Decide", {"id": req, "decision": "Approved", "note": ""}, "/Home/Requests"), "Approved")
    has("Customer is notified of approval", cu.get("/Home/Notifications"), f"request #{req} for {product} was approved")
    order = sql(f"SELECT Id FROM Orders WHERE RequestId={req}")[0]
    down_id, down_amt = sql(f"SELECT Id,Amount FROM InstallmentSchedules WHERE OrderId={order} AND Number=0")[0].split()

    # ---------- Cash -> notifications -> receipt ----------
    has("Owner records the down payment", ow.post("/Home/Cash", {"id": down_id, "amount": down_amt, "operation": "Record"}, "/Home/Payments"), "Cash recorded")
    has("Customer is asked to confirm", cu.get("/Home/Notifications"), "Please confirm you paid it")
    cash = sql(f"SELECT Id FROM CashCollections WHERE ScheduleId={down_id}")[0]
    has("Receipt shows 'waiting' before confirmation", cu.get(f"/Home/Receipt/{cash}"), "Waiting for the customer to confirm")
    has("Customer confirms", cu.post("/Home/Cash", {"id": cash, "operation": "Confirmed"}, "/Home/Payments"), "Receipt confirmed")
    has("Owner gets 'payment received'", ow.get("/Home/Notifications"), "Payment received")
    page = has("Receipt page as customer", cu.get(f"/Home/Receipt/{cash}"), "Cash receipt")
    check("Receipt shows amount and balance", "Remaining balance" in page and "12,000" in page, "")
    has("Receipt page as owner", ow.get(f"/Home/Receipt/{cash}"), "Cash receipt")
    has("Receipt of someone else is hidden", login("customer@demo.local").get(f"/Home/Receipt/{cash}"), "", 404)

    # ---------- Reviews ----------
    has("Review: no stars refused", cu.post(f"/Home/SaveReview/{pid}", {"rating": "", "comment": "Great phone!"}, f"/Home/Apply/{pid}"), "1 to 5 stars")
    has("Review: 6 stars refused", cu.post(f"/Home/SaveReview/{pid}", {"rating": 6, "comment": "Great phone!"}, f"/Home/Apply/{pid}"), "1 to 5 stars")
    has("Review: comment too short", cu.post(f"/Home/SaveReview/{pid}", {"rating": 4, "comment": "ok"}, f"/Home/Apply/{pid}"), "5 to 500")
    has("Review: published", cu.post(f"/Home/SaveReview/{pid}", {"rating": 4, "comment": "Good battery, fast delivery."}, f"/Home/Apply/{pid}"), "review is published")
    has("Review: second save updates it", cu.post(f"/Home/SaveReview/{pid}", {"rating": 5, "comment": "Even better after a week."}, f"/Home/Apply/{pid}"), "was updated")
    check("Only one review stored", sql(f"SELECT COUNT(*) FROM Reviews WHERE ProductId={pid}") == ["1"])
    has("Owner notified of the review", ow.get("/Home/Notifications"), "4-star review")
    has("Owner sees it on Reviews", ow.get("/Home/Reviews"), "Even better after a week.")
    has("Catalog shows the rating", anon.get("/?q=" + urllib.parse.quote(product)), "(1)")
    rv = sql(f"SELECT Id FROM Reviews WHERE ProductId={pid}")[0]
    has("Owner can't delete reviews", ow.post(f"/Home/DeleteReview/{rv}", {}, "/Home/Reviews"), "", 403)
    has("Customer can't hide reviews", cu.post(f"/Home/HideReview/{rv}", {}, "/Home/Reviews"), "", 403)
    has("Admin hides it", ad.post(f"/Home/HideReview/{rv}", {}, "/Home/Reviews"), "visibility changed")
    page = cu.get(f"/Home/Apply/{pid}")[1]
    check("Hidden review not in the public list", "Even better after a week.</p>" not in page)
    check("Author is told it was hidden", "An admin hid your review" in page)
    has("Admin shows it again", ad.post(f"/Home/HideReview/{rv}", {}, "/Home/Reviews"), "visibility changed")

    # ---------- Order status ----------
    has("Cancel refused once a payment is confirmed", ow.post(f"/Home/OrderStatus/{order}", {"status": "Cancelled"}, "/Home/Payments"), "already has confirmed payments")
    has("Customer can't change order status", cu.post(f"/Home/OrderStatus/{order}", {"status": "Delivered"}, "/Home/Payments"), "", 403)
    has("Owner marks delivered", ow.post(f"/Home/OrderStatus/{order}", {"status": "Delivered"}, "/Home/Payments"), "marked as delivered")
    has("Delivered twice is refused", ow.post(f"/Home/OrderStatus/{order}", {"status": "Delivered"}, "/Home/Payments"), "already delivered")
    has("Made-up status refused", ow.post(f"/Home/OrderStatus/{order}", {"status": "Shipped"}, "/Home/Payments"), "", 403)
    has("Customer told it was delivered", cu.get("/Home/Notifications"), "has been delivered")

    # ---------- Overdue + reminders ----------
    sql(f"UPDATE InstallmentSchedules SET DueDate=DATEADD(day,-5,CAST(GETDATE() AS date)) WHERE OrderId={order} AND Number=1;"
        f"UPDATE InstallmentSchedules SET DueDate=DATEADD(day,2,CAST(GETDATE() AS date)) WHERE OrderId={order} AND Number=2")
    has("Payments shows Overdue", cu.get("/Home/Payments"), "Overdue")
    check("Month 1 status saved as Overdue", sql(f"SELECT Status FROM InstallmentSchedules WHERE OrderId={order} AND Number=1") == ["Overdue"])
    msgs = unread_msgs(email)
    check("Customer got an overdue alert", any(m.startswith("Overdue: installment 1") for m in msgs), msgs[-3:])
    check("Customer got a due-soon reminder", any(m.startswith("Reminder: installment 2") for m in msgs), msgs[-3:])
    cu.get("/Home/Payments"); cu.get("/Home/Dashboard")
    check("Each alert is sent only once", sum(m.startswith("Overdue: installment 1") for m in unread_msgs(email)) == 1)
    check("Owner got the overdue alert", any("Overdue: installment 1" in m and "Flow Buyer" in m for m in unread_msgs("owner@demo.local")))
    has("Customer dashboard counts it", cu.get("/Home/Dashboard"), "Overdue installments")

    # ---------- Reports ----------
    page = has("Owner report loads", ow.get("/Home/Reports"), "Cash collected by day")
    check("Report lists the overdue customer", "Flow Buyer" in page)
    has("Report: reversed dates are explained", ow.get("/Home/Reports?from=2030-01-01&to=2020-01-01"), "swapped")
    has("Report: bad date is explained", ow.get("/Home/Reports?from=yesterday"), "wasn't valid")
    has("Report: someone else's shop refused", ow.get("/Home/Reports?shop=99999"), "shops in the list")
    s, csv = ow.get("/Home/ReportCsv")
    check("CSV download contains the receipt", s == 200 and "Flow Buyer" in csv and csv.startswith("﻿Receipt,Date"), csv[:120])
    has("Customer can't open reports", cu.get("/Home/Reports"), "", 403)

    # ---------- Announcements + notification actions ----------
    has("Announcement: bad audience", ad.post("/Home/Announce", {"audience": "Hackers", "message": "Hello everyone"}, "/Home/Notifications"), "Choose who")
    has("Announcement: too short", ad.post("/Home/Announce", {"audience": "All", "message": "Hi"}, "/Home/Notifications"), "5 to 450")
    has("Owner can't announce", ow.post("/Home/Announce", {"audience": "All", "message": "Buy my stuff"}, "/Home/Notifications"), "", 403)
    has("Announcement to customers sent", ad.post("/Home/Announce", {"audience": "Customers", "message": f"Flow test announcement {tag}"}, "/Home/Notifications"), "Announcement sent")
    has("Customer receives it", cu.get("/Home/Notifications"), f"Flow test announcement {tag}")
    check("Owner doesn't receive a customers-only announcement", not any(f"announcement {tag}" in m for m in unread_msgs("owner@demo.local")))
    has("Unread filter works", cu.get("/Home/Notifications?show=unread"), "Mark all read")
    has("Mark all read", cu.post("/Home/ReadAll", {}, "/Home/Notifications"), "marked as read")
    check("Nothing unread now", sql(f"SELECT COUNT(*) FROM Notifications n JOIN Users u ON u.Id=n.UserId WHERE u.Email='{email}' AND IsRead=0") == ["0"])
    nid = sql(f"SELECT MAX(n.Id) FROM Notifications n JOIN Users u ON u.Id=n.UserId WHERE u.Email='{email}'")[0]
    has("Customer can't delete someone else's notification", cu.post("/Home/DeleteNotification/1", {}, "/Home/Notifications"), "doesn't exist")
    has("Delete a notification", cu.post(f"/Home/DeleteNotification/{nid}", {}, "/Home/Notifications"), "Notification deleted")

    # ---------- Second order: cancel returns stock ----------
    stock = int(sql(f"SELECT Stock FROM Products WHERE Id={pid}")[0])
    has("Customer applies again", cu.post(f"/Home/Apply/{pid}", {"months": 6, "addressId": addr}, f"/Home/Apply/{pid}"), "Request sent")
    req2 = sql(f"SELECT MAX(Id) FROM InstallmentRequests WHERE ProductId={pid}")[0]
    has("Owner approves the second", ow.post("/Home/Decide", {"id": req2, "decision": "Approved"}, "/Home/Requests"), "Approved")
    order2 = sql(f"SELECT Id FROM Orders WHERE RequestId={req2}")[0]
    has("Owner cancels it (no payments)", ow.post(f"/Home/OrderStatus/{order2}", {"status": "Cancelled"}, "/Home/Payments"), "returned to stock")
    check("Stock is back", int(sql(f"SELECT Stock FROM Products WHERE Id={pid}")[0]) == stock)
    check("Its schedule is cancelled", sql(f"SELECT DISTINCT Status FROM InstallmentSchedules WHERE OrderId={order2}") == ["Cancelled"])
    sched2 = sql(f"SELECT MIN(Id) FROM InstallmentSchedules WHERE OrderId={order2}")[0]
    has("No cash on a cancelled order", ow.post("/Home/Cash", {"id": sched2, "amount": "10", "operation": "Record"}, "/Home/Payments"), "was cancelled")
    has("Customer told it was cancelled", cu.get("/Home/Notifications"), f"order #{order2}")

    # ---------- Forgotten password ----------
    has("Forgot: bad email", anon.post("/Home/ForgotPassword", {"email": "nope"}, "/Home/ForgotPassword"), "Enter the email")
    page = has("Forgot: unknown email gives the same answer", anon.post("/Home/ForgotPassword", {"email": "ghost@example.com"}, "/Home/ForgotPassword"), "If an account exists")
    check("Forgot: no link for unknown email", "ResetPassword?token=" not in page)
    page = has("Forgot: link for real account (demo mode)", anon.post("/Home/ForgotPassword", {"email": email}, "/Home/ForgotPassword"), "If an account exists")
    link = re.search(r"/Home/ResetPassword\?token=([0-9a-f]{64})", page)
    check("Reset link shown in demo mode", link is not None)
    token = link.group(1)
    rp = f"/Home/ResetPassword?token={token}"
    has("Reset page opens", anon.get(rp), "Choose a new password")
    has("Reset: mismatch refused", anon.post("/Home/ResetPassword", {"token": token, "password": "newpass123", "confirm": "newpass124"}, rp), "don't match")
    has("Reset: weak password refused", anon.post("/Home/ResetPassword", {"token": token, "password": "short", "confirm": "short"}, rp), "8 to 100")
    has("Reset: works", anon.post("/Home/ResetPassword", {"token": token, "password": "newpass123", "confirm": "newpass123"}, rp), "Password changed")
    has("Reset: link can't be reused", anon.get(rp), "invalid, already used or expired")
    has("Reset: forged token refused", anon.post("/Home/ResetPassword", {"token": "0" * 64, "password": "newpass123", "confirm": "newpass123"}, "/Home/ForgotPassword"), "invalid")
    has("Old password no longer works", Client().post("/Home/Login", {"email": email, "password": "start1234"}, "/Home/Login"), "don't match")
    has("New password works", Client().post("/Home/Login", {"email": email, "password": "newpass123"}, "/Home/Login"), "Welcome back")
    check("Only the hash of the token is stored", sql(f"SELECT COUNT(*) FROM PasswordResets WHERE TokenHash='{token}'") == ["0"])
finally:
  import os
  if os.environ.get("KEEP"):
    print("KEEP set: test data left in place for", email, product)
  else:
    # ---------- Clean up everything this test created ----------
    u = f"(SELECT Id FROM Users WHERE Email='{email}')"
    p = f"(SELECT Id FROM Products WHERE Name='{product}')"
    sql(f"""DELETE c FROM CashCollections c JOIN InstallmentSchedules i ON i.Id=c.ScheduleId JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId WHERE r.ProductId IN {p};
DELETE i FROM InstallmentSchedules i JOIN Orders o ON o.Id=i.OrderId JOIN InstallmentRequests r ON r.Id=o.RequestId WHERE r.ProductId IN {p};
DELETE o FROM Orders o JOIN InstallmentRequests r ON r.Id=o.RequestId WHERE r.ProductId IN {p};
DELETE FROM InstallmentRequests WHERE ProductId IN {p}; DELETE FROM Reviews WHERE ProductId IN {p}; DELETE FROM Products WHERE Id IN {p};
DELETE FROM Notifications WHERE UserId IN {u} OR Message LIKE '%{product}%' OR Message LIKE '%Flow Buyer%' OR Message LIKE '%{tag}%';
DELETE FROM Announcements WHERE Message LIKE '%{tag}%'; DELETE FROM PasswordResets WHERE UserId IN {u}; DELETE FROM Addresses WHERE UserId IN {u}; DELETE FROM Users WHERE Id IN {u};""")
    left = sql(f"SELECT COUNT(*) FROM Users WHERE Email='{email}'") + sql(f"SELECT COUNT(*) FROM Products WHERE Name='{product}'")
    print("cleanup:", "done" if left == ["0", "0"] else f"left {left}")

fails = [r for r in results if not r[0]]
print(f"\n==== {len(results) - len(fails)} passed, {len(fails)} failed ====")
for f in fails:
    print("FAIL", f[1])
