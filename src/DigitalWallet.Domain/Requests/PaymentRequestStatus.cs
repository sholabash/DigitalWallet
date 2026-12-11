namespace DigitalWallet.Domain.Requests;

public enum PaymentRequestStatus
{
    Pending = 1,   // waiting for the payer
    Paid = 2,
    Declined = 3,  // the payer said no
    Cancelled = 4  // the requester withdrew it
}
