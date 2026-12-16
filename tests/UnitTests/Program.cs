// Unit tests for InstallmentCalculator (proposal section 10.1) and Ui.Validate (form validation rules).
int passed = 0, failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else failed++;
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail == "" ? "" : "   <- " + detail));
}
void Throws<T>(string name, Action a) where T : Exception
{
    try { a(); Check(name, false, "no exception"); }
    catch (T) { Check(name, true); }
    catch (Exception e) { Check(name, false, e.GetType().Name); }
}

// ---------- Installment calculator ----------
var p = InstallmentCalculator.Calculate(180000, "A", 6, null);
Check("Default plan: 20% down", p.DownPayment == 36000, p.DownPayment.ToString());
Check("Default plan: 8% markup", p.Markup == 14400 && p.Total == 194400, $"{p.Markup} {p.Total}");
Check("Default plan: monthly = financed / months", p.Monthly == 26400 && p.Financed == 158400, $"{p.Monthly}");
Check("Schedule has down payment + 6 months", p.Payments.Count == 7);
Check("Schedule adds up to the total exactly", p.Payments.Sum() == p.Total, p.Payments.Sum().ToString());

// Proposal example: Rs 300,000, 8% markup, 6 months -> total 324,000.
var ex = InstallmentCalculator.Calculate(300000, "A", 6, new PlanRule(20, 8));
Check("Proposal example: total payable 324,000", ex.Total == 324000, ex.Total.ToString());

var odd = InstallmentCalculator.Calculate(99999.99m, "B", 9, new PlanRule(25, 7.5m));
Check("Rounding: last month absorbs the paisa", odd.Payments.Sum() == odd.Total, $"{odd.Payments.Sum()} vs {odd.Total}");
Check("Rounding: every amount has at most 2 decimals", odd.Payments.All(x => x == Math.Round(x, 2)));
Check("Shop rule: 25% down used", odd.DownPayment == Math.Round(99999.99m * 0.25m, 2));

var low = InstallmentCalculator.Calculate(100000, "A", 3, new PlanRule(5, 0));
Check("A shop rule can't go below 20% down", low.DownPayment == 20000, low.DownPayment.ToString());
Check("0% markup is allowed", low.Total == 100000);
var d = InstallmentCalculator.Calculate(100000, "D", 6, new PlanRule(20, 8));
Check("Grade D needs at least 30% down", d.DownPayment == 30000, d.DownPayment.ToString());

Check("Grade A allows 12 months", InstallmentCalculator.Check("A", 12) == null);
Check("Grade C allows 9 months", InstallmentCalculator.Check("C", 9) == null);
Check("Grade C refuses 12 months", InstallmentCalculator.Check("C", 12)?.Contains("at most 9") == true);
Check("Grade D refuses 9 months", InstallmentCalculator.Check("D", 9)?.Contains("at most 6") == true);
Check("7 months is not a plan", InstallmentCalculator.Check("A", 7) != null);
Throws<ArgumentOutOfRangeException>("Price 0 is rejected", () => InstallmentCalculator.Calculate(0, "A", 3, null));
Throws<ArgumentException>("Grade C over 12 months is rejected", () => InstallmentCalculator.Calculate(1000, "C", 12, null));
Throws<ArgumentException>("Down payment >= total is rejected", () => InstallmentCalculator.Split(100, 100, 3));

// ---------- Field validation ----------
string? V(string module, string field, string? value) => Ui.Validate(module, field, value, out _);
Check("Price: valid", V("Products", "Price", "180000") == null);
Check("Price: negative", V("Products", "Price", "-1")?.Contains("at least 1") == true);
Check("Price: text", V("Products", "Price", "abc")?.Contains("number") == true);
Check("Price: 3 decimals", V("Products", "Price", "1.005")?.Contains("2 decimal") == true);
Check("Stock: fraction", V("Products", "Stock", "1.5")?.Contains("whole number") == true);
Check("Name: blank is required", V("Categories", "Name", "   ")?.Contains("required") == true);
Check("Name: too long", V("Categories", "Name", new string('x', 101))?.Contains("at most 100") == true);
Check("Grade: Z refused", V("Products", "Grade", "Z") != null);
Check("Description: optional", V("Products", "Description", "") == null);
Check("CNIC: valid", V("CustomerProfiles", "CNIC", "35202-1234567-1") == null);
Check("CNIC: without dashes", V("CustomerProfiles", "CNIC", "3520212345671") != null);
Check("Phone: 0300-1234567", V("Account", "Phone", "0300-1234567") == null);
Check("Phone: +92 300 1234567", V("Account", "Phone", "+92 300 1234567") == null);
Check("Phone: landline refused", V("Account", "Phone", "051-1234567") != null);
Check("Latitude: 91 refused", V("Addresses", "Latitude", "91")?.Contains("at most 90") == true);
Check("Down %: 95 refused", V("InstallmentRules", "DownPercent", "95")?.Contains("at most 90") == true);
Check("Months: 7 refused", V("InstallmentRules", "Months", "7") != null);

Console.WriteLine($"\n==== {passed} passed, {failed} failed ====");
return failed == 0 ? 0 : 1;
