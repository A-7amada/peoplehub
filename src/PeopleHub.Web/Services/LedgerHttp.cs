using PeopleHub.Application.Common;
namespace PeopleHub.Web.Services;

/// <summary>US-D2-001: ILedgerHttp over the short-timeout "ledgerhub" HttpClient. A sleeping free-tier host fails fast into the outbox retry.</summary>
public class LedgerHttp(IHttpClientFactory http) : ILedgerHttp
{
    public async Task<(int Status, string Body)> PostJsonAsync(string url, string json) =>
        await Send(new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });

    public async Task<(int Status, string Body)> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string> headers)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        return await Send(req);
    }

    async Task<(int, string)> Send(HttpRequestMessage req)
    {
        using var resp = await http.CreateClient("ledgerhub").SendAsync(req);
        return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync());
    }
}
