/// <summary>Down payment and markup percentages a shop sets for one plan length.</summary>
public record PlanRule(decimal DownPercent, decimal MarkupPercent);

/// <summary>A fully calculated installment plan. Payments[0] is the down payment, then one amount per month.</summary>
public record InstallmentPlan(int Months, decimal Price, decimal DownPayment, decimal Markup, decimal Total, decimal Financed, decimal Monthly, IReadOnlyList<decimal> Payments);

/// <summary>
/// Business rules for installment plans (proposal section 10.1), kept free of the database so they can be unit tested:
///   Markup = Price x Markup%;  Total = Price + Markup;  Financed = Total - Down payment;  Monthly = Financed / Months.
/// </summary>
public static class InstallmentCalculator
{
    public static readonly int[] Durations = [3, 6, 9, 12];
    public const decimal DefaultDownPercent = 20, DefaultMarkupPercent = 8, GradeDMinDownPercent = 30;

    /// <summary>Longest plan for a condition grade: D at most 6 months, C at most 9, otherwise 12.</summary>
    public static int MaxMonths(string? grade) => grade == "D" ? 6 : grade == "C" ? 9 : 12;

    /// <summary>Lowest down payment % allowed: 30% for grade D items, else 20%. A shop rule can ask for more, never less.</summary>
    public static decimal MinDownPercent(string? grade) => grade == "D" ? GradeDMinDownPercent : DefaultDownPercent;

    /// <summary>Returns why a plan length isn't allowed, or null if it is.</summary>
    public static string? Check(string? grade, int months) =>
        !Durations.Contains(months) ? "Choose a plan of 3, 6, 9 or 12 months."
        : months > MaxMonths(grade) ? $"Grade {grade} items can be paid over at most {MaxMonths(grade)} months."
        : null;

    public static InstallmentPlan Calculate(decimal price, string? grade, int months, PlanRule? rule)
    {
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be positive.");
        if (Check(grade, months) is { } error) throw new ArgumentException(error, nameof(months));
        var downPercent = Math.Max(MinDownPercent(grade), rule?.DownPercent ?? DefaultDownPercent);
        var markupPercent = rule?.MarkupPercent ?? DefaultMarkupPercent;
        var down = Math.Round(price * downPercent / 100, 2);
        var markup = Math.Round(price * markupPercent / 100, 2);
        var total = price + markup;
        var payments = Split(down, total, months);
        return new(months, price, down, markup, total, total - down, payments[1], payments);
    }

    /// <summary>Down payment first, then equal monthly amounts; the last month absorbs the rounding so the sum is exact.</summary>
    public static IReadOnlyList<decimal> Split(decimal down, decimal total, int months)
    {
        if (down >= total) throw new ArgumentException("The down payment must be less than the total.");
        var monthly = Math.Round((total - down) / months, 2);
        var list = new List<decimal> { down };
        for (int i = 1; i <= months; i++) list.Add(i == months ? total - down - monthly * (months - 1) : monthly);
        return list;
    }
}
