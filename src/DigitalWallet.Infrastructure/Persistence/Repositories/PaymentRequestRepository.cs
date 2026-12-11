using DigitalWallet.Application.Abstractions;
using DigitalWallet.Domain.Requests;
using Microsoft.EntityFrameworkCore;

namespace DigitalWallet.Infrastructure.Persistence.Repositories;

internal sealed class PaymentRequestRepository(AppDbContext db) : IPaymentRequestRepository
{
    public void Add(PaymentRequest request) => db.PaymentRequests.Add(request);

    public Task<PaymentRequest?> GetByIdAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.PaymentRequests.SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);

    public async Task<IReadOnlyList<PaymentRequestRow>> ListForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        // One query that joins users twice (requester and payer) to get both names.
        var rows = await (
                from request in db.PaymentRequests.AsNoTracking()
                join requester in db.Users.AsNoTracking() on request.RequesterUserId equals requester.Id
                join payer in db.Users.AsNoTracking() on request.PayerUserId equals payer.Id
                where request.RequesterUserId == userId || request.PayerUserId == userId
                orderby request.CreatedAtUtc descending
                select new { request, RequesterName = requester.FullName, PayerName = payer.FullName })
            .Take(200) // plenty for a personal list
            .ToListAsync(cancellationToken);

        return rows.Select(r => new PaymentRequestRow(r.request, r.RequesterName, r.PayerName)).ToList();
    }
}
