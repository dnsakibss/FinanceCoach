using System.ComponentModel.DataAnnotations;

namespace FinanceCoach.Data;

/// <summary>Belongs to one user. <see cref="FinanceDb"/> fills in the owner and hides other users' rows.</summary>
public interface IOwned
{
    string UserId { get; set; }
}

/// <summary>One line from a bank statement. Money in is positive, money out is negative.</summary>
public class Transaction : IOwned
{
    public int Id { get; set; }
    [MaxLength(450)] public string UserId { get; set; } = "";
    public DateOnly Date { get; set; }
    [MaxLength(500)] public required string Description { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(50)] public required string Category { get; set; }

    /// <summary>The description with reference numbers removed, used to recognise the same merchant again.</summary>
    [MaxLength(500)] public required string MerchantKey { get; set; }

    public int StatementImportId { get; set; }
    public StatementImport? StatementImport { get; set; }
}

/// <summary>One uploaded file, kept so that an import can be undone.</summary>
public class StatementImport : IOwned
{
    public int Id { get; set; }
    [MaxLength(450)] public string UserId { get; set; } = "";
    [MaxLength(260)] public required string FileName { get; set; }
    [MaxLength(100)] public required string Account { get; set; }
    public DateTime ImportedAtUtc { get; set; }
    public List<Transaction> Transactions { get; set; } = [];
}

/// <summary>A category the user picked for a merchant. It wins over the built-in keywords.</summary>
public class MerchantRule : IOwned
{
    public int Id { get; set; }
    [MaxLength(450)] public string UserId { get; set; } = "";
    [MaxLength(500)] public required string MerchantKey { get; set; }
    public bool IsMoneyIn { get; set; }
    [MaxLength(50)] public required string Category { get; set; }
}

/// <summary>One request to the AI coach. Kept after an account is deleted, so the monthly total stays right.</summary>
public class CoachRequest
{
    public int Id { get; set; }
    [MaxLength(450)] public required string UserId { get; set; }
    public DateTime SentAtUtc { get; set; }
}
