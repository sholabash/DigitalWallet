using DigitalWallet.Domain.Wallets;

namespace DigitalWallet.Application.Abstractions;

/// <summary>Filters for the Activity page. Null means "don't filter on this".</summary>
public sealed record ActivityFilter(
    Guid OwnerId,
    Guid? WalletId,
    TransactionType? TransactionType,
    EntryType? Direction,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string? Search,
    int Page,
    int PageSize);
