namespace DigitalWallet.Application.Abstractions;

/// <summary>
/// Who is making the request. Implemented in the API layer from the JWT token,
/// so the Application layer never has to know about HTTP.
/// </summary>
public interface ICurrentUser
{
    Guid UserId { get; }
}
