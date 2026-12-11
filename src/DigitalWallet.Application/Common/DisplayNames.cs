namespace DigitalWallet.Application.Common;

/// <summary>Privacy helper: we show other people as "Bola O.", never their full name.</summary>
public static class DisplayNames
{
    public static string Short(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "Wallet owner",
            1 => parts[0],
            _ => $"{parts[0]} {parts[^1][0]}."
        };
    }
}
