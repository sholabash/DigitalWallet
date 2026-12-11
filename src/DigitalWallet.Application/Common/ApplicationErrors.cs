namespace DigitalWallet.Application.Common;

// Each exception maps to one HTTP status code in the API's GlobalExceptionHandler.

/// <summary>404 - the thing does not exist, or belongs to someone else.</summary>
public sealed class NotFoundException(string resource, object id)
    : Exception($"{resource} '{id}' was not found.");

/// <summary>401 - wrong email or password, or no valid token.</summary>
public sealed class AuthenticationFailedException()
    : Exception("Invalid email or password.");

/// <summary>403 - logged in, but not allowed (e.g. the account is suspended).</summary>
public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>409 - the request clashes with the current state (e.g. email already used).</summary>
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
    public ConflictException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>409 - another request changed the same data at the same moment.</summary>
public sealed class ConcurrencyConflictException(Exception innerException)
    : ConflictException("The data was changed by another request. Please try again.", innerException);

/// <summary>409 - a unique database rule was broken (same email, same idempotency key...).</summary>
public sealed class DuplicateKeyException(Exception innerException)
    : ConflictException("A record with the same unique value already exists.", innerException);
