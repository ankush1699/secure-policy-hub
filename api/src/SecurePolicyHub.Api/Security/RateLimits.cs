using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace SecurePolicyHub.Api.Security;

/// <summary>Requests allowed per minute.</summary>
internal sealed class RateLimitSettings
{
    public int Credentials { get; init; } = 10;
    public int Session { get; init; } = 60;
    public int Everything { get; init; } = 300;
}

internal static class RateLimits
{
    /// <summary>For endpoints that take a password: per address, because the caller is not known yet.</summary>
    public const string Credentials = nameof(Credentials);
    public const string Session = nameof(Session);

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, _) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
            {
                context.HttpContext.Response.Headers.RetryAfter =
                    Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            }

            return ValueTask.CompletedTask;
        };

        options.AddPolicy(Credentials, context => PerMinute(AddressOf(context), Settings(context).Credentials));
        options.AddPolicy(Session, context => PerMinute(AddressOf(context), Settings(context).Session));
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => PerMinute(
            context.User.Identity?.Name is { } userId ? $"user:{userId}" : AddressOf(context),
            Settings(context).Everything));
    }

    private static RateLimitPartition<string> PerMinute(string caller, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(caller, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
        });

    private static RateLimitSettings Settings(HttpContext context) =>
        context.RequestServices.GetRequiredService<RateLimitSettings>();

    private static string AddressOf(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null)
        {
            return "address:unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        // One IPv6 customer gets at least a /64 and could otherwise use a new address for each guess.
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? $"address:{new IPNetwork(MaskTo64Bits(address), 64)}"
            : $"address:{address}";
    }

    private static IPAddress MaskTo64Bits(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes);
    }
}
