using Microsoft.AspNetCore.Identity;

/// <summary>
/// Realistic demo content so the app looks like a working marketplace: five laptop shops in different cities (one still waiting
/// for admin approval), new and used laptops with photos and condition checks, customers with installment plans at different
/// stages (paid off, on time, overdue, awaiting delivery, pending, rejected, cancelled), cash receipts, reviews and notifications.
/// Runs once at startup (Db.Initialize) and is skipped when the data is already there. Turn it off with "DemoData": false in appsettings.json.
/// All demo accounts use the password Demo@12345. Photos: wwwroot/demo/laptops (credits in credits.html there).
/// </summary>
public static class DemoData
{
    const string Password = "Demo@12345", Marker = "Laptop Hub";

    record ShopInfo(string Key, string OwnerName, string OwnerEmail, string OwnerPhone, string Name, string Address, decimal Lat, decimal Lng, string Phone, string Status, (int Months, decimal Down, decimal Markup)[] Rules);
    record Laptop(string Shop, string Photo, string Name, string Description, decimal Price, int Stock, string Grade, string? Wear);
    record Customer(string Key, string Name, string Email, string Phone, string Cnic, string Occupation, decimal Income, string Address, decimal Lat, decimal Lng);

    static readonly ShopInfo[] Shops =
    [
        new("M", "Imran Qureshi", "owner@demo.local", "0300-5123456", "Metro Electronics", "Shop 14, Bank Road, Saddar, Rawalpindi", 33.5984m, 73.0441m, "051-5560123", "Approved",
            [(3, 20, 4), (6, 20, 8), (9, 25, 12), (12, 30, 15)]),
        new("H", "Bilal Ahmed", "bilal.owner@demo.local", "0321-4455667", "Laptop Hub", "Shop 36, Ground Floor, Hafeez Centre, Gulberg III, Lahore", 31.5165m, 74.3434m, "042-35761234", "Approved",
            [(3, 20, 5), (6, 20, 9), (9, 25, 13), (12, 25, 16)]),
        new("T", "Sana Khan", "sana.owner@demo.local", "0333-2211445", "TechZone Computers", "Shop 112, Techno City Mall, I.I. Chundrigar Road, Karachi", 24.8497m, 67.0080m, "021-32412345", "Approved",
            [(3, 20, 6), (6, 25, 10), (9, 30, 14), (12, 30, 18)]),
        new("C", "Usman Tariq", "usman.owner@demo.local", "0345-5566778", "Capital Laptops", "Office 5, Jinnah Avenue, Blue Area, Islamabad", 33.7104m, 73.0560m, "051-2871234", "Approved",
            [(3, 20, 3), (6, 20, 7), (9, 20, 10), (12, 25, 13)]),
        new("P", "Hamza Yousaf", "hamza.owner@demo.local", "0315-9876543", "Smart Choice Electronics", "Shop 8, University Road, Peshawar", 34.0003m, 71.4870m, "091-5701234", "Pending", []),
    ];

    // Photo = file name in wwwroot/demo/laptops. Wear = what the shop noted in the condition check (null = brand new).
    static readonly Laptop[] Laptops =
    [
        new("C", "macbook-air-m1", "Apple MacBook Air 13\" M1 (8GB / 256GB)", "Apple M1 chip, 8GB unified memory, 256GB SSD, 13.3-inch Retina display. Sealed box with 1-year shop warranty.", 199999, 5, "A", null),
        new("T", "macbook-pro-14-m1pro", "Apple MacBook Pro 14\" M1 Pro (16GB / 512GB)", "M1 Pro 8-core CPU, 14-core GPU, 16GB memory, 512GB SSD, Liquid Retina XDR display. Box packed with 67W charger.", 449999, 2, "A", null),
        new("H", "macbook-pro-14-2021", "Apple MacBook Pro 14\" 2021 (M1 Pro, 16GB / 1TB)", "Silver, 16GB memory, 1TB SSD. Battery health 91% with 142 cycles. Original 67W charger included.", 335000, 1, "A", "Like new: no marks on the lid or palm rest, battery health 91%."),
        new("M", "macbook-pro-13-m1", "Apple MacBook Pro 13\" M1 2020 (8GB / 256GB)", "Space grey, M1 chip, Touch Bar, 8GB memory, 256GB SSD. Battery health 86%. Charger included.", 159000, 2, "B", "Light scuffs on the bottom panel, screen and keyboard perfect, battery 86%."),
        new("H", "macbook-pro-16-2019", "Apple MacBook Pro 16\" 2019 (Core i7, 16GB / 512GB)", "Core i7-9750H, Radeon Pro 5300M 4GB, 16GB RAM, 512GB SSD, 16-inch Retina display. Battery 82%.", 210000, 1, "B", "Minor wear on a few keys and a small dent on one corner."),
        new("T", "macbook-pro-15-2016", "Apple MacBook Pro 15\" 2016 Touch Bar (Core i7, 16GB / 256GB)", "Core i7, 16GB RAM, 256GB SSD, Radeon Pro 450. Good for students and office work.", 92000, 1, "C", "Visible scratches on the lid, battery health 78% (service recommended)."),
        new("M", "macbook-pro-15-retina", "Apple MacBook Pro 15\" Retina 2015 (Core i7, 16GB / 512GB)", "Core i7, 16GB RAM, 512GB SSD, Retina display, full set of ports including HDMI and SD card.", 78000, 1, "C", "Scratches on the lid and slight wear of the screen coating near the edges."),
        new("C", "thinkpad-t590", "Lenovo ThinkPad T590 (Core i5-8365U, 16GB / 512GB)", "15.6-inch Full HD, 16GB RAM, 512GB NVMe SSD, backlit keyboard with numeric pad, fingerprint reader.", 72000, 3, "B", "Light marks on the palm rest, everything tested and working."),
        new("M", "thinkpad-t440s", "Lenovo ThinkPad T440s (Core i5-4300U, 8GB / 256GB)", "Budget office laptop, 14-inch, 8GB RAM, 256GB SSD. Works perfectly; cosmetic wear only.", 32000, 2, "D", "Heavy wear on the palm rest, cracked bottom corner, battery 60%."),
        new("T", "thinkpad-t460", "Lenovo ThinkPad T460 (Core i5-6300U, 8GB / 256GB)", "14-inch Full HD, 8GB RAM, 256GB SSD, dual batteries for long use.", 42000, 3, "C", "Scratches on the lid, keyboard shine on common keys."),
        new("H", "thinkpad-t470", "Lenovo ThinkPad T470 (Core i5-7300U, 8GB / 256GB)", "14-inch Full HD IPS, 8GB RAM, 256GB SSD, Windows 11 Pro installed. Imported UK stock.", 48000, 4, "B", "Clean unit with light signs of use on the lid."),
        new("T", "thinkpad-t430", "Lenovo ThinkPad T430 (Core i5-3320M, 8GB / 320GB HDD)", "Classic 14-inch ThinkPad with DVD writer. Ideal for basic office and school work.", 28000, 2, "D", "Worn keyboard, scratches all over, battery about 55%."),
        new("C", "thinkpad-t480s", "Lenovo ThinkPad T480s (Core i7-8650U, 16GB / 512GB)", "14-inch Full HD touch, 16GB RAM, 512GB SSD, Thunderbolt 3, fingerprint reader.", 78000, 3, "A", "Excellent condition, no visible marks."),
        new("H", "thinkpad-t14", "Lenovo ThinkPad T14 Gen 2 (Core i5-1135G7, 16GB / 512GB)", "14-inch Full HD, 16GB RAM, 512GB SSD, Wi-Fi 6, backlit keyboard. Under 1 year of use.", 105000, 2, "A", "Looks brand new; battery health 95%."),
        new("C", "thinkpad-x1-carbon-g7", "Lenovo ThinkPad X1 Carbon Gen 7 (Core i7-8665U, 16GB / 512GB)", "Ultralight 1.09 kg carbon-fibre body, 14-inch Full HD, 16GB RAM, 512GB SSD.", 118000, 1, "A", "Excellent condition, very light use."),
        new("T", "dell-xps-13", "Dell XPS 13 9315 (Core i7-1250U, 16GB / 512GB)", "13.4-inch FHD+ InfinityEdge display, 16GB RAM, 512GB SSD, Windows 11. Brand new, sealed.", 324999, 2, "A", null),
        new("M", "dell-latitude-5480", "Dell Latitude 5480 (Core i5-7300U, 8GB / 256GB)", "14-inch, 8GB RAM, 256GB SSD, HDMI, webcam. Reliable office laptop.", 45000, 6, "B", "Small scratches on the lid; screen and keyboard in very good shape."),
        new("H", "dell-latitude-e6540", "Dell Latitude E6540 (Core i7-4810MQ, 8GB / 500GB)", "15.6-inch with numeric keypad and DVD writer, Core i7 quad-core.", 36000, 2, "C", "Paint worn on the palm rest, small crack near the hinge cover."),
        new("T", "hp-elitebook-840-g4", "HP EliteBook 840 G4 (Core i5-7300U, 8GB / 256GB)", "14-inch Full HD, 8GB RAM, 256GB SSD, aluminium body, backlit keyboard.", 52000, 3, "B", "Light scratches on the lid, otherwise clean."),
        new("C", "hp-elitebook-840-g8", "HP EliteBook 840 G8 (Core i5-1145G7, 16GB / 512GB)", "14-inch Full HD, 16GB RAM, 512GB SSD, Wi-Fi 6, Iris Xe graphics. Recent model in great shape.", 128000, 2, "A", "Excellent condition, battery health 93%."),
        new("M", "hp-elitebook-850-g5", "HP EliteBook 850 G5 (Core i7-8650U, 16GB / 512GB)", "15.6-inch Full HD, 16GB RAM, 512GB SSD, numeric keypad.", 69000, 2, "B", "Minor scuffs on the corners."),
        new("C", "hp-elitebook-840-g1", "HP EliteBook 840 G1 (Core i5-4300U, 4GB / 128GB)", "Entry-level 14-inch laptop for browsing and documents. RAM upgrade available on request.", 26000, 2, "D", "Heavy scratches, faded keys, battery about 50%."),
        new("H", "hp-pavilion-15", "HP Pavilion 15 (Core i5-1335U, 16GB / 512GB)", "15.6-inch Full HD, 13th-gen Core i5, 16GB RAM, 512GB SSD, Windows 11. Brand new with HP warranty.", 174999, 4, "A", null),
        new("T", "ideapad-gaming-3", "Lenovo IdeaPad Gaming 3 (Ryzen 5 5600H, RTX 3050, 16GB / 512GB)", "15.6-inch 120Hz Full HD, Ryzen 5 5600H, RTX 3050 4GB, 16GB RAM, 512GB SSD. Brand new.", 229999, 3, "A", null),
        new("C", "ideapad-320", "Lenovo IdeaPad 320 (Core i5-7200U, 8GB / 1TB)", "15.6-inch, 8GB RAM, 1TB hard disk. Good budget family laptop.", 39000, 2, "C", "Scratches on the lid and palm rest, works perfectly."),
        new("M", "legion-y520", "Lenovo Legion Y520 (Core i7-7700HQ, GTX 1050 Ti, 16GB)", "15.6-inch Full HD IPS, GTX 1050 Ti 4GB, 16GB RAM, 256GB SSD + 1TB HDD. Red backlit keyboard.", 88000, 2, "B", "Light wear on the lid, fans cleaned and repasted."),
        new("H", "zenbook-duo", "ASUS ZenBook Duo UX481 (Core i7-10510U, 16GB / 512GB)", "Dual-screen laptop with 12.6-inch ScreenPad Plus, GeForce MX250, 16GB RAM, 512GB SSD.", 165000, 1, "A", "Very clean, both screens perfect."),
        new("M", "zenbook-ux305", "ASUS ZenBook UX305 (Core M, 8GB / 256GB)", "Thin and fanless 13.3-inch laptop, silent, ideal for students.", 34000, 1, "C", "Scuffed corners and lid scratches."),
        new("C", "zenbook-s14", "ASUS Zenbook S 14 (Core Ultra 7 258V, 32GB / 1TB)", "14-inch 3K OLED, Intel Core Ultra 7 with AI engine, 32GB RAM, 1TB SSD, Scandinavian White. Brand new.", 439999, 2, "A", null),
        new("T", "acer-aspire-e5", "Acer Aspire E5-432 (Celeron N2940, 4GB / 500GB)", "14-inch laptop for online classes, Office and browsing. Cheapest way to get a laptop on installments.", 22000, 3, "C", "Lid scratches, minor keyboard wear."),
        new("H", "acer-nitro-v15", "Acer Nitro V 15 (Core i5-13420H, RTX 4050, 16GB / 512GB)", "15.6-inch 144Hz Full HD, RTX 4050 6GB, 16GB DDR5, 512GB SSD. Brand new, box packed.", 289999, 3, "A", null),
        new("T", "hp-spectre-x360", "HP Spectre x360 13 (Core i7-8550U, 16GB / 512GB)", "Convertible 2-in-1 with touch screen and pen support, 16GB RAM, 512GB SSD.", 125000, 1, "A", "Excellent condition, pen included."),
        new("M", "yoga-530", "Lenovo Yoga 530 (Ryzen 5 2500U, 8GB / 256GB)", "14-inch touch 2-in-1, folds into a tablet, 8GB RAM, 256GB SSD.", 62000, 2, "B", "Light scratches on the hinge area."),
        new("P", "", "Dell Latitude 7490 (Core i7-8650U, 16GB / 512GB)", "14-inch Full HD, 16GB RAM, 512GB SSD.", 66000, 3, "B", "Light signs of use."),
        new("P", "", "HP ProBook 450 G7 (Core i5-10210U, 8GB / 256GB)", "15.6-inch Full HD, 8GB RAM, 256GB SSD.", 70000, 2, "B", "Light signs of use."),
    ];

    static readonly Customer[] Customers =
    [
        new("ali", "Ali Hassan", "customer@demo.local", "0300-1112233", "37405-1234567-1", "Bank officer", 110000, "House 45, Street 7, Satellite Town, Rawalpindi", 33.6411m, 73.0703m),
        new("ayesha", "Ayesha Malik", "ayesha@demo.local", "0301-2345678", "35202-4567891-2", "Software engineer", 180000, "House 12, Street 4, DHA Phase 5, Lahore", 31.4630m, 74.4120m),
        new("hassan", "Hassan Raza", "hassan@demo.local", "0312-3456789", "42101-2345678-9", "Accountant", 95000, "Flat 3B, Block 13-D, Gulshan-e-Iqbal, Karachi", 24.9180m, 67.0970m),
        new("fatima", "Fatima Noor", "fatima@demo.local", "0322-4567890", "61101-3456789-4", "University student and tutor", 45000, "House 7, Street 21, G-11/2, Islamabad", 33.6680m, 72.9960m),
        new("zain", "Zain Abbas", "zain@demo.local", "0334-5678901", "37405-5678912-3", "Graphic designer", 120000, "House 210, Sixth Road, Rawalpindi", 33.6390m, 73.0750m),
        new("mariam", "Mariam Siddiqui", "mariam@demo.local", "0300-6789012", "35201-6789123-8", "School teacher", 70000, "House 88, Block R, Johar Town, Lahore", 31.4700m, 74.2720m),
    ];

    // Customer, laptop photo, months, days ago it was requested, outcome, paid installments (incl. down payment), note.
    // "Paid" counts confirmed cash; the next one gets a receipt waiting for the customer's confirmation when Unconfirmed is true.
    record Plan(string Customer, string Photo, int Months, int DaysAgo, string Status, int Paid = 0, bool Unconfirmed = false, string Note = "", bool Delivered = true);
    static readonly Plan[] Plans =
    [
        new("ayesha", "macbook-air-m1", 12, 122, "Approved", Paid: 5),                 // on time, next installment due soon
        new("hassan", "thinkpad-t480s", 6, 160, "Approved", Paid: 5),                  // one installment overdue
        new("fatima", "acer-aspire-e5", 3, 125, "Approved", Paid: 4),                  // fully paid -> Completed
        new("zain", "legion-y520", 9, 72, "Approved", Paid: 2),                        // overdue at Metro (the demo owner)
        new("mariam", "thinkpad-t14", 6, 28, "Approved", Paid: 1, Unconfirmed: true),  // receipt waiting for confirmation
        new("ali", "hp-elitebook-850-g5", 6, 0, "Approved", Paid: 0, Unconfirmed: true, Delivered: false), // demo customer: confirm the down payment
        new("ayesha", "ideapad-gaming-3", 12, 59, "Approved", Paid: 2),                // reminder: installment due in 2 days
        new("hassan", "dell-latitude-5480", 3, 190, "Approved", Paid: 4),              // fully paid -> Completed
        new("ali", "macbook-pro-13-m1", 9, 1, "Pending"),                              // the demo owner has a request to decide
        new("zain", "zenbook-s14", 12, 2, "Pending"),
        new("fatima", "thinkpad-t470", 6, 0, "Pending"),
        new("mariam", "macbook-pro-14-m1pro", 6, 1, "Pending"),
        new("fatima", "dell-xps-13", 12, 21, "Rejected", Note: "The monthly installment is more than half of your stated income. Please try a lower-priced model or a larger down payment."),
        new("ali", "thinkpad-t440s", 6, 15, "Cancelled"),
    ];

    static readonly (string Customer, string Photo, int Rating, string Comment, int DaysAgo)[] Reviews =
    [
        ("ayesha", "macbook-air-m1", 5, "Sealed box as promised and the shop explained the installment plan clearly. Paying monthly in cash at the shop is very convenient.", 110),
        ("hassan", "thinkpad-t480s", 4, "Condition exactly as described, battery lasts around 5 hours. Delivery took one day longer than promised.", 150),
        ("fatima", "acer-aspire-e5", 4, "Perfect for my online classes. Finished all 3 installments and got a receipt every time.", 30),
        ("zain", "legion-y520", 3, "Runs games well but the fans are loud under load. The shop helped quickly when I had a charger issue.", 60),
        ("mariam", "thinkpad-t14", 5, "Looks brand new and the keyboard is excellent for long typing sessions. Very honest seller.", 25),
        ("hassan", "dell-latitude-5480", 5, "Great value office laptop. Completed my plan in 3 months with no hidden charges.", 95),
        ("ayesha", "ideapad-gaming-3", 4, "Good gaming laptop for the price; the RTX 3050 handles most games on medium settings.", 45),
    ];

    public static void Seed(Db db)
    {
        if (db.Scalar("SELECT 1 FROM Shops WHERE Name=@p0", Marker) != null) return;
        var hasher = new PasswordHasher<string>();
        var category = Convert.ToInt32(db.Scalar("SELECT Id FROM Categories WHERE Name='Laptops'"));
        var today = DateTime.Today;
        db.InTransaction(tx =>
        {
            int User(string name, string email, string phone, string role, int daysAgo)
            {
                var id = tx.Scalar("SELECT Id FROM Users WHERE Email=@p0", email);
                if (id != null)
                {
                    // The built-in demo accounts are called "Owner"/"Customer": give them real names and phone numbers.
                    tx.Exec("UPDATE Users SET Name=CASE WHEN Name IN('Owner','Customer') THEN @p0 ELSE Name END,Phone=COALESCE(Phone,@p1) WHERE Id=@p2", name, phone, id);
                    return Convert.ToInt32(id);
                }
                return Convert.ToInt32(tx.Scalar("INSERT Users(Name,Email,Phone,PasswordHash,Role,CreatedAt) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4,@p5)",
                    name, email, phone, hasher.HashPassword(email, Password), role, today.AddDays(-daysAgo).AddHours(10).ToUniversalTime()));
            }

            // ---- Shops, owners and their plan rules ----
            var shopIds = new Dictionary<string, int>(); var owners = new Dictionary<string, int>();
            foreach (var s in Shops)
            {
                var owner = owners[s.Key] = User(s.OwnerName, s.OwnerEmail, s.OwnerPhone, "Owner", 240);
                var existing = tx.Scalar("SELECT TOP 1 Id FROM Shops WHERE OwnerId=@p0 AND Name=@p1", owner, s.Name);
                if (existing != null)
                {
                    shopIds[s.Key] = Convert.ToInt32(existing);
                    tx.Exec("UPDATE Shops SET Address=@p0,Latitude=@p1,Longitude=@p2,Phone=@p3 WHERE Id=@p4", s.Address, s.Lat, s.Lng, s.Phone, existing);
                }
                else shopIds[s.Key] = Convert.ToInt32(tx.Scalar("INSERT Shops(OwnerId,Name,Address,Latitude,Longitude,Status,Phone) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)",
                    owner, s.Name, s.Address, s.Lat, s.Lng, s.Status, s.Phone));
                if (s.Rules.Length > 0 && tx.Scalar("SELECT 1 FROM InstallmentRules WHERE ShopId=@p0", shopIds[s.Key]) == null)
                    foreach (var r in s.Rules)
                        tx.Exec("INSERT InstallmentRules(ShopId,Months,DownPercent,MarkupPercent) VALUES(@p0,@p1,@p2,@p3)", shopIds[s.Key], r.Months, r.Down, r.Markup);
            }

            // ---- Laptops with photos and condition checks ----
            var products = new Dictionary<string, (int Id, Laptop L)>();
            var rnd = new Random(7);
            foreach (var l in Laptops)
            {
                var id = Convert.ToInt32(tx.Scalar("INSERT Products(ShopId,CategoryId,Name,Description,Price,Stock,ConditionType,Grade) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7)",
                    shopIds[l.Shop], category, l.Name, l.Description, l.Price, l.Stock, l.Wear == null ? "New" : "Used", l.Grade));
                if (l.Photo != "")
                {
                    products[l.Photo] = (id, l);
                    var p = Probabilities(l.Grade, rnd);
                    tx.Exec("INSERT ProductImages(ProductId,Path,AiGrade,PA,PB,PC,PD) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)", id, $"/demo/laptops/{l.Photo}.jpg", l.Grade, p[0], p[1], p[2], p[3]);
                }
                tx.Exec("INSERT ConditionAssessments(ProductId,Grade,Reason,AiGrade,AiConfidence,CreatedAt) VALUES(@p0,@p1,@p2,@p3,@p4,@p5)", id, l.Grade,
                    l.Wear ?? "Brand new, sealed box.", l.Wear == null ? DBNull.Value : l.Grade, l.Wear == null ? DBNull.Value : Math.Round(0.62m + (decimal)rnd.NextDouble() * 0.3m, 4),
                    today.AddDays(-rnd.Next(3, 40)).ToUniversalTime());
            }

            // ---- Customers ----
            var customers = new Dictionary<string, (int Id, int Address)>();
            foreach (var c in Customers)
            {
                var id = User(c.Name, c.Email, c.Phone, "Customer", 200);
                if (tx.Scalar("SELECT 1 FROM CustomerProfiles WHERE UserId=@p0", id) == null)
                    tx.Exec("INSERT CustomerProfiles(UserId,CNIC,Occupation,Income) VALUES(@p0,@p1,@p2,@p3)", id, c.Cnic, c.Occupation, c.Income);
                var address = tx.Scalar("SELECT TOP 1 Id FROM Addresses WHERE UserId=@p0 ORDER BY Id", id)
                    ?? tx.Scalar("INSERT Addresses(UserId,Address,Latitude,Longitude) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3)", id, c.Address, c.Lat, c.Lng);
                customers[c.Key] = (id, Convert.ToInt32(address));
            }

            // ---- Installment requests, orders, schedules and cash receipts ----
            foreach (var plan in Plans)
            {
                var (pid, l) = products[plan.Photo]; var (uid, addr) = customers[plan.Customer]; var shop = Shops.First(s => s.Key == l.Shop);
                var r = shop.Rules.FirstOrDefault(x => x.Months == plan.Months);
                var calc = InstallmentCalculator.Calculate(l.Price, l.Grade, plan.Months, new PlanRule(r.Down, r.Markup));
                var asked = Past(today.AddDays(-plan.DaysAgo).AddHours(11), 3);
                var decided = plan.Status == "Pending" ? (DateTime?)null : Past(asked.AddHours(5), 1);
                var rid = Convert.ToInt32(tx.Scalar("INSERT InstallmentRequests(UserId,ProductId,AddressId,Months,DownPayment,Total,Status,Note,CreatedAt,DecidedAt) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)",
                    uid, pid, addr, plan.Months, calc.DownPayment, calc.Total, plan.Status, plan.Note, asked.ToUniversalTime(), decided?.ToUniversalTime()));
                var owner = owners[l.Shop];
                Note(tx, owner, $"New installment request #{rid}: {l.Name} over {plan.Months} months.", "/Home/Requests", asked, plan.Status != "Pending");
                if (plan.Status == "Cancelled") Note(tx, owner, $"The customer cancelled request #{rid} ({l.Name}).", "/Home/Requests", asked.AddHours(4), true);
                if (plan.Status is "Approved" or "Rejected")
                    Note(tx, uid, $"Your request #{rid} for {l.Name} was {plan.Status.ToLower()}.{(plan.Note == "" ? "" : " Note: " + plan.Note)}",
                        plan.Status == "Approved" ? "/Home/Payments" : "/Home/Requests", decided!.Value, plan.DaysAgo > 7);
                if (plan.Status != "Approved") continue;

                var start = asked.Date;
                var paidOff = plan.Paid >= calc.Payments.Count;
                var status = paidOff ? "Completed" : plan.Delivered ? "Delivered" : "Awaiting delivery";
                var oid = Convert.ToInt32(tx.Scalar("INSERT Orders(RequestId,Status,CreatedAt,UpdatedAt) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3)",
                    rid, status, decided!.Value.ToUniversalTime(), (paidOff ? start.AddMonths(plan.Months) : start.AddDays(2)).ToUniversalTime()));
                for (int i = 0; i < calc.Payments.Count; i++)
                {
                    var due = start.AddMonths(i);
                    var sid = Convert.ToInt32(tx.Scalar("INSERT InstallmentSchedules(OrderId,Number,Amount,DueDate,Status) OUTPUT INSERTED.Id VALUES(@p0,@p1,@p2,@p3,@p4)",
                        oid, i, calc.Payments[i], due, i < plan.Paid ? "Paid" : due < today ? "Overdue" : "Due"));
                    var what = $"{Ui.Money(calc.Payments[i])} for {(i == 0 ? "the down payment" : "installment " + i)} of {l.Name}";
                    if (i < plan.Paid)
                    {
                        var paidOn = Past(i == 0 ? decided.Value : due.AddDays(-rnd.Next(0, 4)).AddHours(12 + rnd.Next(0, 6)), 1);
                        tx.Exec("INSERT CashCollections(ScheduleId,Amount,Status,CreatedAt) VALUES(@p0,@p1,'Confirmed',@p2)", sid, calc.Payments[i], paidOn.ToUniversalTime());
                        Note(tx, owner, $"Payment received: the customer confirmed {what}.", "/Home/Payments", paidOn.AddHours(3), true);
                    }
                    else if (i == plan.Paid && plan.Unconfirmed)
                    {
                        var on = Past(decided.Value.AddMinutes(30), 0.5);
                        tx.Exec("INSERT CashCollections(ScheduleId,Amount,Status,CreatedAt) VALUES(@p0,@p1,'Pending',@p2)", sid, calc.Payments[i], on.ToUniversalTime());
                        Note(tx, uid, $"The shop recorded {what}. Please confirm you paid it.", "/Home/Payments", on, false);
                    }
                }
            }

            // ---- Reviews from customers who bought the laptop ----
            foreach (var (c, photo, rating, comment, days) in Reviews)
            {
                var (pid, l) = products[photo];
                tx.Exec("INSERT Reviews(UserId,ProductId,Rating,Comment,CreatedAt) VALUES(@p0,@p1,@p2,@p3,@p4)", customers[c].Id, pid, rating, comment, today.AddDays(-days).AddHours(20).ToUniversalTime());
                Note(tx, owners[l.Shop], $"New {rating}-star review for {l.Name}.", "/Home/Reviews", today.AddDays(-days).AddHours(20), true);
            }

            // ---- An announcement from the admin to everyone ----
            var admin = Convert.ToInt32(tx.Scalar("SELECT TOP 1 Id FROM Users WHERE Role='Admin' ORDER BY Id"));
            const string welcome = "Welcome to InstallEase! Pay your installments in cash at your shop and confirm every receipt in the app so your record stays accurate.";
            var sent = tx.Exec("INSERT Notifications(UserId,Message,IsRead,CreatedAt,Link) SELECT Id,@p0,1,@p1,'/Home/Notifications' FROM Users WHERE Active=1 AND Id<>@p2",
                "📢 " + welcome, today.AddDays(-30).AddHours(9).ToUniversalTime(), admin);
            tx.Exec("INSERT Announcements(CreatedBy,Audience,Message,Recipients,CreatedAt) VALUES(@p0,'All',@p1,@p2,@p3)", admin, welcome, sent, today.AddDays(-30).AddHours(9).ToUniversalTime());
            return Outcome.Done("Demo data added.");
        });
    }

    /// <summary>The given time, or a few hours ago if it would be in the future (seeding early in the morning).</summary>
    static DateTime Past(DateTime at, double hoursAgo) => at > DateTime.Now.AddHours(-hoursAgo) ? DateTime.Now.AddHours(-hoursAgo) : at;

    static void Note(Db.Tx tx, int user, string message, string link, DateTime at, bool read) =>
        tx.Exec("INSERT Notifications(UserId,Message,Link,IsRead,CreatedAt) VALUES(@p0,@p1,@p2,@p3,@p4)", user, message, link, read, (at > DateTime.Now ? DateTime.Now : at).ToUniversalTime());

    /// <summary>Plausible AI class probabilities for a photo whose grade is known (the top class matches the grade).</summary>
    static decimal[] Probabilities(string grade, Random rnd)
    {
        var p = new double[4]; var top = "ABCD".IndexOf(grade);
        for (int i = 0; i < 4; i++) p[i] = i == top ? 0.55 + rnd.NextDouble() * 0.35 : rnd.NextDouble() * 0.1 / (1 + Math.Abs(i - top));
        var sum = p.Sum();
        return p.Select(x => Math.Round((decimal)(x / sum), 4)).ToArray();
    }
}
