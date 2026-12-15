using System.Text;
using System.Text.RegularExpressions;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CO4029_BE.Application.Services;

/// <summary>
/// Writes in the background with its own scope, so a slow or failing database (often the cause of the 500)
/// neither delays nor changes the response. Only the exception type, message and stack frames are kept.
/// </summary>
public partial class ErrorLogWriter : IErrorLogWriter
{
    private readonly IServiceScopeFactory scopes;
    private readonly TimeProvider time;
    private readonly ILogger<ErrorLogWriter> logger;

    public ErrorLogWriter(IServiceScopeFactory scopes, TimeProvider time, ILogger<ErrorLogWriter> logger)
    {
        this.scopes = scopes;
        this.time = time;
        this.logger = logger;
    }

    public Task RecordApiErrorAsync(Exception exception, string? context)
    {
        ErrorLog entry;
        try
        {
            entry = new ErrorLog
            {
                Source = ErrorSources.Api,
                Level = ErrorLevels.Error,
                Message = Truncate(Scrub($"{exception.GetType().Name}: {exception.Message}"), ErrorLogService.MaxMessageLength)!,
                Detail = Truncate(StackFrames(exception), ErrorLogService.MaxDetailLength),
                Context = Truncate(context, ErrorLogService.MaxContextLength),
                Platform = ClientPlatforms.Other,
                CreatedAt = time.GetUtcNow()
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not build the error_log entry");
            return Task.CompletedTask;
        }

        return Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IErrorLogRepository>().CreateAsync(entry);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not record an API error in error_log");
            }
        });
    }

    /// <summary>Stack frames of the exception and its inner exceptions (types only, no messages).</summary>
    private static string? StackFrames(Exception exception)
    {
        var builder = new StringBuilder();
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current != exception)
                builder.Append("--- Inner: ").AppendLine(current.GetType().FullName);
            if (current.StackTrace != null)
                builder.AppendLine(current.StackTrace);
        }
        return builder.Length == 0 ? null : builder.ToString().TrimEnd();
    }

    /// <summary>Masks bearer tokens and JWTs in case an exception message quotes one.</summary>
    public static string Scrub(string text) =>
        JwtPattern().Replace(BearerPattern().Replace(text, "Bearer ***"), "***");

    public static string? Truncate(string? text, int maxLength) =>
        text == null || text.Length <= maxLength ? text : text[..maxLength];

    [GeneratedRegex(@"Bearer\s+\S+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"eyJ[\w-]+\.[\w-]+\.[\w-]+")]
    private static partial Regex JwtPattern();
}
