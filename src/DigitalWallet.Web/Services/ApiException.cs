namespace DigitalWallet.Web.Services;

/// <summary>An error returned by the API, with a message we can show to the user.</summary>
public sealed class ApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
