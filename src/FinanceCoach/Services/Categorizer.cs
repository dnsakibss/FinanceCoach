using System.Text.RegularExpressions;

namespace FinanceCoach.Services;

public static class Categories
{
    public const string Income = "Income";
    public const string Transfers = "Transfers";
    public const string Other = "Other";

    public static readonly string[] All =
    [
        "Groceries", "Eating out", "Transport", "Housing", "Bills and utilities", "Phone and internet", "Shopping",
        "Health", "Education", "Entertainment", "Travel", "Family and gifts", "Fees and charges", "Cash withdrawal",
        Other, Income, Transfers,
    ];

    /// <summary>Moving money between your own accounts is neither spending nor income.</summary>
    public static bool IsSpending(string category) => category is not (Income or Transfers);
}

/// <summary>Picks a category from words in the description. Edit <see cref="Keywords"/> to teach it new merchants.</summary>
public static partial class Categorizer
{
    // The first match wins, so specific entries come before general ones.
    private static readonly (string Category, string[] Words)[] Keywords =
    [
        ("Fees and charges", ["service charge", "annual fee", "sms charge", "maintenance fee", "excise duty", "vat on", "late fee", "bank charge", "atm fee"]),
        ("Cash withdrawal", ["atm", "cash withdrawal", "cash out", "cashout"]),
        (Categories.Transfers, ["own account", "add money", "credit card payment", "card bill payment", "fund transfer to self", "dps", "fdr"]),
        ("Eating out", ["foodpanda", "pathao food", "uber eats", "restaurant", "cafe", "coffee", "pizza", "burger", "kfc", "bfc", "kacchi", "biryani", "sultan's dine", "starbucks", "mcdonald", "bakery"]),
        ("Groceries", ["shwapno", "agora", "meena bazar", "chaldal", "unimart", "grocery", "supermarket", "super shop", "daily shopping", "walmart", "tesco", "lidl", "aldi"]),
        ("Phone and internet", ["grameenphone", "robi", "airtel", "banglalink", "teletalk", "mobile recharge", "recharge", "internet", "broadband", "link3", "amber it"]),
        ("Bills and utilities", ["desco", "dpdc", "bpdb", "nesco", "palli bidyut", "wasa", "titas", "electricity", "gas bill", "water bill", "utility"]),
        ("Transport", ["uber", "pathao", "obhai", "metro rail", "railway", "fuel", "petrol", "cng", "filling station", "parking", "toll"]),
        ("Travel", ["biman", "us-bangla", "novoair", "airlines", "airways", "hotel", "resort", "booking.com", "airbnb", "gozayaan", "sharetrip"]),
        ("Health", ["pharmacy", "hospital", "clinic", "diagnostic", "doctor", "medicine", "lazz pharma", "arogga", "popular diagnostic"]),
        ("Education", ["school", "college", "university", "tuition", "coaching", "udemy", "coursera", "rokomari", "10 minute school"]),
        ("Entertainment", ["netflix", "spotify", "youtube", "cineplex", "cinema", "chorki", "hoichoi", "steam", "playstation"]),
        ("Housing", ["rent", "house rent", "landlord", "apartment"]),
        ("Family and gifts", ["gift", "donation", "zakat", "family support"]),
        ("Shopping", ["daraz", "aarong", "bata", "apex", "yellow", "amazon", "star tech", "ryans", "pickaboo", "ikea", "fashion"]),
    ];

    private static readonly string[] IncomeWords = ["salary", "payroll", "interest", "profit credit", "bonus", "remittance", "dividend"];
    private static readonly string[] RefundWords = ["refund", "reversal", "cashback", "returned"];

    private static readonly (string Category, Regex Pattern)[] Rules =
        Keywords.Select(k => (k.Category, WordPattern(k.Words))).ToArray();
    private static readonly Regex Income = WordPattern(IncomeWords);
    private static readonly Regex Refund = WordPattern(RefundWords);

    public static string Categorize(string description, decimal amount)
    {
        var match = Rules.FirstOrDefault(r => r.Pattern.IsMatch(description)).Category;
        if (amount < 0) return match ?? Categories.Other;

        // Money in is income, unless it is a refund (which reduces that category) or your own transfer.
        if (Refund.IsMatch(description)) return match ?? Categories.Other;
        if (Income.IsMatch(description)) return Categories.Income;
        return match == Categories.Transfers ? match : Categories.Income;
    }

    /// <summary>"POS 88121 SHWAPNO DHANMONDI 03/12" and "POS 90417 SHWAPNO DHANMONDI 09/12" give the same key.</summary>
    public static string MerchantKey(string description) =>
        NotLetters().Replace(ReferenceNumbers().Replace(description.ToUpperInvariant(), " "), " ").Trim();

    // Whole words only, so "rent" doesn't match "current".
    private static Regex WordPattern(IEnumerable<string> words) =>
        new($@"(?<![\p{{L}}\p{{N}}])({string.Join('|', words.Select(Regex.Escape))})(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [GeneratedRegex(@"\S*\d\S*")] private static partial Regex ReferenceNumbers();
    [GeneratedRegex(@"[^\p{L}\p{M}]+")] private static partial Regex NotLetters();
}
