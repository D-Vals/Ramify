#nullable enable

using System.Net;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Middleware;

internal sealed class LocalAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        HttpRequest request = context.Request;
        string host = request.Host.Host;
        if (!IsLoopback(context.Connection.RemoteIpAddress) || !IsLocalHost(host) || !IsAllowedOrigin(request))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(SimulationApiError.InvalidRequest);
            return;
        }

        await next(context);
    }

    private static bool IsLoopback(IPAddress? address) =>
        address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static bool IsLocalHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        IPAddress.TryParse(host.Trim('[', ']'), out IPAddress? address) && IsLoopback(address);

    private static bool IsAllowedOrigin(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Origin", out var origin))
        {
            return true;
        }

        return origin.Count == 1 &&
            Uri.TryCreate(origin[0], UriKind.Absolute, out Uri? originUri) &&
            Uri.TryCreate($"{request.Scheme}://{request.Host}", UriKind.Absolute, out Uri? requestUri) &&
            Uri.Compare(originUri, requestUri, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
    }
}
