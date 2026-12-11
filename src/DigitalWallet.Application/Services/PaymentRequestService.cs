using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Common;
using DigitalWallet.Application.DTOs;
using DigitalWallet.Domain.Common;
using DigitalWallet.Domain.Requests;
using DigitalWallet.Domain.Users;

namespace DigitalWallet.Application.Services;

/// <summary>Ask someone for money; they pay it (a normal transfer) or decline it.</summary>
public sealed class PaymentRequestService(
    IPaymentRequestRepository requests,
    IUserRepository users,
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    TransferService transfers,
    ICurrentUser currentUser,
    TimeProvider time)
{
    public async Task<PaymentRequestResponse> CreateAsync(CreatePaymentRequestRequest request, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;

        var wallet = await wallets.GetByIdAsync(request.ToWalletId, cancellationToken);
        if (wallet is null || wallet.OwnerId != me)
            throw new NotFoundException("Wallet", request.ToWalletId);

        var payer = await FindUserByEmailAsync(request.PayerEmail, cancellationToken);
        var paymentRequest = PaymentRequest.Create(wallet, payer.Id, request.Amount, request.Note, time.GetUtcNow().UtcDateTime);

        requests.Add(paymentRequest);
        await unitOfWork.CommitAsync(cancellationToken);

        return ToResponse(paymentRequest, me, requesterName: string.Empty, payerName: payer.FullName);
    }

    /// <summary>Everything I asked for (Outgoing) and everything others asked me to pay (Incoming).</summary>
    public async Task<IReadOnlyList<PaymentRequestResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var rows = await requests.ListForUserAsync(me, cancellationToken);
        return rows.Select(r => ToResponse(r.Request, me, r.RequesterName, r.PayerName)).ToList();
    }

    /// <summary>
    /// Pays an incoming request with a normal transfer. Marking it Paid happens in the SAME
    /// database transaction as the transfer, and the request's version column stops two
    /// parallel "Pay" clicks from both succeeding.
    /// </summary>
    public async Task<TransactionResponse> PayAsync(
        Guid requestId, PayRequestRequest body, string idempotencyKey, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;

        var paymentRequest = await requests.GetByIdAsync(requestId, cancellationToken);
        if (paymentRequest is null || paymentRequest.PayerUserId != me)
            throw new NotFoundException("Payment request", requestId);

        var transfer = new TransferRequest
        {
            FromWalletId = body.FromWalletId,
            ToWalletId = paymentRequest.RequesterWalletId,
            Amount = paymentRequest.Amount,
            Note = paymentRequest.Note ?? "Payment request"
        };

        return await transfers.TransferAsUserAsync(me, transfer, idempotencyKey, cancellationToken,
            afterTransfer: async transaction =>
            {
                // Re-read on every attempt (a retry clears loaded objects), then change state.
                // If it was already paid, MarkPaid throws and the transfer is NOT saved.
                var current = await requests.GetByIdAsync(requestId, cancellationToken)
                    ?? throw new NotFoundException("Payment request", requestId);
                current.MarkPaid(transaction.Id, time.GetUtcNow().UtcDateTime);
            });
    }

    public async Task DeclineAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var paymentRequest = await requests.GetByIdAsync(requestId, cancellationToken);
        if (paymentRequest is null || paymentRequest.PayerUserId != currentUser.UserId)
            throw new NotFoundException("Payment request", requestId);

        paymentRequest.Decline(time.GetUtcNow().UtcDateTime);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task CancelAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var paymentRequest = await requests.GetByIdAsync(requestId, cancellationToken);
        if (paymentRequest is null || paymentRequest.RequesterUserId != currentUser.UserId)
            throw new NotFoundException("Payment request", requestId);

        paymentRequest.Cancel(time.GetUtcNow().UtcDateTime);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    private async Task<User> FindUserByEmailAsync(string email, CancellationToken cancellationToken)
    {
        try
        {
            return await users.GetByEmailAsync(User.NormalizeEmail(email), cancellationToken)
                ?? throw new NotFoundException("User", email);
        }
        catch (DomainException)
        {
            throw new NotFoundException("User", email); // invalid email format
        }
    }

    private static PaymentRequestResponse ToResponse(PaymentRequest r, Guid me, string requesterName, string payerName)
    {
        var outgoing = r.RequesterUserId == me;
        return new PaymentRequestResponse(
            r.Id,
            outgoing ? "Outgoing" : "Incoming",
            DisplayNames.Short(outgoing ? payerName : requesterName),
            r.Amount,
            r.Currency,
            r.Note,
            r.Status.ToString(),
            r.CreatedAtUtc,
            r.RespondedAtUtc);
    }
}
