using System.Globalization;

namespace CO4029_BE.Application.Services;

/// <summary>Vietnam time (UTC+7, no daylight saving) used for "by day" and "by hour" grouping.</summary>
public static class VietnamTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateTime FromUtc(DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);

    public static DateOnly Date(DateTime utc) => DateOnly.FromDateTime(FromUtc(utc));

    /// <summary>Every Vietnam calendar day touched by [fromUtc, toUtc).</summary>
    public static IEnumerable<DateOnly> Days(DateTime fromUtc, DateTime toUtc)
    {
        var last = Date(toUtc.AddTicks(-1));
        for (var day = Date(fromUtc); day <= last; day = day.AddDays(1))
            yield return day;
    }

    public static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>The [from, to) window of the statistics and log queries.</summary>
public readonly record struct ReportingPeriod(DateTime FromUtc, DateTime ToUtc)
{
    public const int DefaultDays = 30;
    public const int MaxDays = 366;

    /// <summary>
    /// <c>to</c> defaults to now and <c>from</c> to 30 days before <c>to</c>. A date without a time means a whole
    /// Vietnam calendar day (so <c>to=2026-12-15</c> includes that day); a date-time without an offset is UTC.
    /// </summary>
    public static ReportingPeriod Resolve(string? from, string? to, DateTime nowUtc)
    {
        var toUtc = ParseBoundary(to, isEnd: true, "to") ?? nowUtc;
        var fromUtc = ParseBoundary(from, isEnd: false, "from") ?? toUtc.AddDays(-DefaultDays);
        if (fromUtc >= toUtc)
            throw new ArgumentException("from phải trước to.");
        if (toUtc - fromUtc > TimeSpan.FromDays(MaxDays))
            throw new ArgumentException($"Khoảng thời gian không được dài quá {MaxDays} ngày.");
        return new ReportingPeriod(fromUtc, toUtc);
    }

    public static DateTime? ParseBoundary(string? value, bool isEnd, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            var start = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - VietnamTime.Offset, DateTimeKind.Utc);
            return isEnd ? start.AddDays(1) : start;
        }
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces, out var moment))
        {
            return moment.UtcDateTime;
        }
        throw new ArgumentException($"{field} không đúng định dạng ngày ISO-8601.");
    }

    /// <summary>DateTime from a JSON body as UTC; a value without an offset is taken as UTC.</summary>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
