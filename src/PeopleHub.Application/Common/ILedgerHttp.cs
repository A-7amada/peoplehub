namespace PeopleHub.Application.Common;

/// <summary>Outbound HTTP port for the LedgerHub contract (US-D2-001). Kept behind an interface so Application stays free of
/// HTTP plumbing and tests stub the transport. Implemented in the Web host with a short-timeout HttpClient.</summary>
public interface ILedgerHttp
{
    /// <summary>POST JSON without auth headers (pairing). Returns the status code and response body.</summary>
    Task<(int Status, string Body)> PostJsonAsync(string url, string json);
    /// <summary>POST JSON with the contract headers. Returns the status code and response body.</summary>
    Task<(int Status, string Body)> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string> headers);
}
