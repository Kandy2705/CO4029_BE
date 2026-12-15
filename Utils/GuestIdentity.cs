using System.Text.RegularExpressions;

namespace CO4029_BE.Utils;

/// <summary>The optional X-Guest-Id header: a UUID the app generates once. Anything else is ignored.</summary>
public static partial class GuestIdentity
{
    public const string HeaderName = "X-Guest-Id";

    public static string? Parse(string? header)
    {
        var value = header?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 64 || !UuidPattern().IsMatch(value))
            return null;
        return value.ToLowerInvariant();
    }

    public static string? FromRequest(HttpContext context) =>
        Parse(context.Request.Headers[HeaderName].FirstOrDefault());

    [GeneratedRegex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")]
    private static partial Regex UuidPattern();
}
