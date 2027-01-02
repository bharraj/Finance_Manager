using Finance.Household;

namespace Finance.Web;

public enum LedgerKind { Expense, Contribution, Budget }

// Each confirmed form produces a single immutable row. Budget rows are revisions.
public sealed class LedgerRecord
{
    public long Id { get; set; }
    public required Guid HomeId { get; init; }
    public required string AuthorId { get; init; }
    public required string RecordedBy { get; init; }
    public required Guid SubmissionId { get; init; }
    public DateTime RecordedUtc { get; init; } = DateTime.UtcNow;
    public required LedgerKind Kind { get; init; }
    public required DateOnly Date { get; init; }
    public required long Cents { get; init; }
    public Category? Category { get; init; }
}
