using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
namespace PeopleHub.Web.Services;

/// <summary>Render terminates TLS and forwards every request through its own proxy, so RemoteIpAddress is the proxy, not the visitor.
/// Without X-Forwarded-For the "auth" rate limit would put every visitor in one bucket. Render appends the client address, so only
/// the last hop is trusted (ForwardLimit 1): a client-supplied X-Forwarded-For cannot choose its own bucket. The proxy addresses are
/// not fixed, so the known-proxy lists are cleared; run behind Render (or another proxy that overwrites the header) only.</summary>
public static class ProxyHeaders
{
    public static void Configure(ForwardedHeadersOptions o)
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 1;
        o.KnownNetworks.Clear(); o.KnownProxies.Clear();
    }
}
