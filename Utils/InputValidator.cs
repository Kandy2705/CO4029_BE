using System.Net.Mail;

namespace CO4029_BE.Utils;

public static class InputValidator
{
    /// <summary>Supabase Auth's default minimum password length.</summary>
    public const int MinPasswordLength = 6;

    public static string RequireEmail(string? email, string field = "Email")
    {
        var value = email?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 254
            || !MailAddress.TryCreate(value, out var parsed) || parsed.Address != value
            || !value.Contains('.', StringComparison.Ordinal))
        {
            throw new ArgumentException($"{field} không hợp lệ.");
        }
        return value;
    }

    public static string RequirePassword(string? password, string field = "Mật khẩu")
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new ArgumentException($"{field} phải có ít nhất {MinPasswordLength} ký tự.");
        if (password.Length > 72)
            throw new ArgumentException($"{field} không được dài quá 72 ký tự.");
        return password;
    }

    public static string RequireOtp(string? otp)
    {
        var value = otp?.Trim();
        if (string.IsNullOrEmpty(value))
            throw new ArgumentException("Mã OTP là bắt buộc.");
        return value;
    }

    /// <summary>Trimmed text that must be present and at most <paramref name="maxLength"/> characters.</summary>
    public static string RequireText(string? value, int maxLength, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException($"{field} là bắt buộc.");
        if (text.Length > maxLength)
            throw new ArgumentException($"{field} không được dài quá {maxLength} ký tự.");
        return text;
    }

    /// <summary>Trimmed text or null when blank; longer than <paramref name="maxLength"/> is rejected.</summary>
    public static string? OptionalText(string? value, int maxLength, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        if (text.Length > maxLength)
            throw new ArgumentException($"{field} không được dài quá {maxLength} ký tự.");
        return text;
    }

    /// <summary>Null, or a finite number ≥ 0.</summary>
    public static double? OptionalNonNegative(double? value, string field)
    {
        if (value is { } number && (!double.IsFinite(number) || number < 0))
            throw new ArgumentException($"{field} phải là số không âm.");
        return value;
    }

    public static void RequirePaging(int page, int pageSize)
    {
        if (page < 1)
            throw new ArgumentException("page phải lớn hơn hoặc bằng 1.");
        if (pageSize is < 1 or > 100)
            throw new ArgumentException("pageSize phải nằm trong khoảng 1 đến 100.");
    }

    /// <summary>Optional id taken from a request; blank means "not given".</summary>
    public static string? OptionalId(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
