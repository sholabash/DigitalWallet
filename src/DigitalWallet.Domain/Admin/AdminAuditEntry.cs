namespace DigitalWallet.Domain.Admin;

/// <summary>
/// One line in the admin audit log: WHO did WHAT to WHICH record, WHEN and WHY.
/// Like ledger entries, audit entries are only ever added - never edited or deleted.
/// Regulators expect this for any system where staff can change customer accounts.
/// </summary>
public sealed class AdminAuditEntry
{
    public const int MaxReasonLength = 300;

    public Guid Id { get; private set; }
    public Guid AdminUserId { get; private set; }
    public string Action { get; private set; } = string.Empty;     // e.g. "FreezeWallet"
    public string TargetType { get; private set; } = string.Empty; // "Wallet" or "User"
    public Guid TargetId { get; private set; }
    public string? Reason { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private AdminAuditEntry() { } // for EF Core

    public static AdminAuditEntry Record(Guid adminUserId, string action, string targetType, Guid targetId,
        string? reason, DateTime nowUtc)
    {
        var trimmed = reason?.Trim();
        if (trimmed?.Length > MaxReasonLength)
            trimmed = trimmed[..MaxReasonLength];

        return new AdminAuditEntry
        {
            Id = Guid.CreateVersion7(),
            AdminUserId = adminUserId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Reason = string.IsNullOrEmpty(trimmed) ? null : trimmed,
            CreatedAtUtc = nowUtc
        };
    }
}
