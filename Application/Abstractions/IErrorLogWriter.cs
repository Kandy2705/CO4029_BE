namespace CO4029_BE.Application.Abstractions;

/// <summary>Records the API's own unexpected errors in error_log. Best-effort: never throws.</summary>
public interface IErrorLogWriter
{
    /// <param name="context">"&lt;METHOD&gt; &lt;route template&gt;" of the failing request.</param>
    /// <returns>The background write; callers do not need to await it.</returns>
    Task RecordApiErrorAsync(Exception exception, string? context);
}
