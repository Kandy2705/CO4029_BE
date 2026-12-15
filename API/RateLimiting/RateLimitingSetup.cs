using System.Threading.RateLimiting;
using CO4029_BE.API.Contracts.Responses;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.API.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>Guest-accessible routes: 60 requests per minute per client IP.</summary>
    public const string Public = "public";

    /// <summary>The guest assistant: 10 requests per minute per client IP.</summary>
    public const string GuestChat = "guest-chat";

    public const string RejectedMessage = "Bạn gửi quá nhiều yêu cầu, vui lòng thử lại sau.";
}

public static class RateLimitingSetup
{
    /// <summary>Per-IP fixed windows; the limits can be lowered through RateLimiting:PublicPerMinute / GuestChatPerMinute.</summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var publicLimit = config.GetValue("RateLimiting:PublicPerMinute", 60);
        var guestChatLimit = config.GetValue("RateLimiting:GuestChatPerMinute", 10);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                await response.WriteAsJsonAsync(
                    ApiResponse<object?>.Fail(RateLimitPolicies.RejectedMessage, "RATE_LIMITED"), cancellationToken);
            };
            options.AddPolicy(RateLimitPolicies.Public, context => PerClientIp(context, publicLimit));
            options.AddPolicy(RateLimitPolicies.GuestChat, context => PerClientIp(context, guestChatLimit));
        });
        return services;
    }

    /// <summary>
    /// Azure App Service puts a front end in front of the app that appends the client address to X-Forwarded-For.
    /// </summary>
    public static IServiceCollection AddClientIpForwarding(this IServiceCollection services)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            // Only the last entry, the one the front end appended: earlier entries are whatever the client sent.
            options.ForwardLimit = 1;
            // The App Service front ends have no fixed or published addresses, so the default "loopback only"
            // lists would ignore every forwarded header. The app is reachable only through those front ends.
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });
        return services;
    }

    private static RateLimitPartition<string> PerClientIp(HttpContext context, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
}
