using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using PeopleHub.Web.Services;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>Rate limiting behind Render's proxy: the client address comes from the last X-Forwarded-For hop.</summary>
public class ProxyHeadersTests
{
    static async Task<string> Ip(string? forwarded)
    {
        var o = new ForwardedHeadersOptions(); ProxyHeaders.Configure(o);
        var ctx = new DefaultHttpContext(); ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.7"); // Render's proxy
        if (forwarded != null) ctx.Request.Headers["X-Forwarded-For"] = forwarded;
        var mw = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, Microsoft.Extensions.Options.Options.Create(o));
        await mw.Invoke(ctx); return ctx.Connection.RemoteIpAddress!.ToString();
    }
    [Fact] public async Task TheLastForwardedHopIsTheClient() => Assert.Equal("203.0.113.9", await Ip("203.0.113.9"));
    [Fact] public async Task AClientCannotChooseItsOwnBucketBySpoofingTheHeader() => Assert.Equal("203.0.113.9", await Ip("1.2.3.4, 203.0.113.9"));
    [Fact] public void OptionsTrustOnlyOneHop()
    {
        var o = new ForwardedHeadersOptions(); ProxyHeaders.Configure(o);
        Assert.Equal(1, o.ForwardLimit); Assert.True(o.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedFor)); Assert.Empty(o.KnownProxies); Assert.Empty(o.KnownNetworks);
    }
}
