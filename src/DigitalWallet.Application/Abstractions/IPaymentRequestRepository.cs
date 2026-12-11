using DigitalWallet.Domain.Requests;

namespace DigitalWallet.Application.Abstractions;

/// <summary>A request plus both people's names (read in one query).</summary>
public sealed record PaymentRequestRow(PaymentRequest Request, string RequesterName, string PayerName);

public interface IPaymentRequestRepository
{
    void Add(PaymentRequest request);

    /// <summary>Tracked: changes (Paid, Declined...) are saved on commit.</summary>
    Task<PaymentRequest?> GetByIdAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Requests where the user is the requester OR the payer, newest first.</summary>
    Task<IReadOnlyList<PaymentRequestRow>> ListForUserAsync(Guid userId, CancellationToken cancellationToken);
}
