namespace DigitalWallet.Domain.Common;

/// <summary>
/// Thrown when a business rule is broken (e.g. negative amount).
/// The API layer turns these into HTTP 400/422 responses.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
