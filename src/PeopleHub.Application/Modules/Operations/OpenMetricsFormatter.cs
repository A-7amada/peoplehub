using System.Globalization;
using System.Text;
namespace PeopleHub.Application.Modules.Operations;

/// <summary>One job's series in the metrics output (PH1-011). Runs comes from the persisted run record; Failures and LastSuccessAgeSeconds are in-process and reset on restart; ConsecutiveFailures and DeadLettered are persisted.</summary>
public record JobMetric(string Name, long Runs, long Failures, int ConsecutiveFailures, bool DeadLettered, double? LastSuccessAgeSeconds);

/// <summary>Renders request and job metrics in the OpenMetrics / Prometheus text format, which an OpenTelemetry Collector (prometheus receiver) or any Prometheus-compatible scraper reads.
/// No new package and no paid service: the in-process counters and the persisted job state are the source. Names follow the OpenTelemetry HTTP semantic-convention style with a peoplehub_ prefix.</summary>
public static class OpenMetricsFormatter
{
    public static string Render(IEnumerable<RouteMetric> routes, IEnumerable<JobMetric>? jobs = null)
    {
        var rs = routes.OrderBy(r => r.Route, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder();
        Family(sb, "peoplehub_http_server_requests", "counter", "Completed requests per route.", rs, r => r.Requests, "_total");
        Family(sb, "peoplehub_http_server_errors", "counter", "Requests per route that ended with status 500 or higher.", rs, r => r.Errors, "_total");
        Family(sb, "peoplehub_http_server_active_requests", "gauge", "Requests in flight per route.", rs, r => r.InFlight, "");
        Family(sb, "peoplehub_http_server_duration_mean_milliseconds", "gauge", "Mean request duration per route.", rs, r => r.MeanMilliseconds, "");
        Family(sb, "peoplehub_http_server_duration_max_milliseconds", "gauge", "Slowest request duration per route.", rs, r => r.MaxMilliseconds, "");
        var js = (jobs ?? []).OrderBy(j => j.Name, StringComparer.Ordinal).ToList();
        JobFamily(sb, "peoplehub_job_runs", "counter", "Completed runs per job (persisted across restarts).", js, j => j.Runs, "_total");
        JobFamily(sb, "peoplehub_job_failures", "counter", "Failed runs per job in this process; resets when the host restarts.", js, j => j.Failures, "_total");
        JobFamily(sb, "peoplehub_job_consecutive_failures", "gauge", "Consecutive failures per job (persisted); resets on success or operator requeue.", js, j => j.ConsecutiveFailures, "");
        JobFamily(sb, "peoplehub_job_deadlettered", "gauge", "1 while the job is dead-lettered and excluded from automatic runs.", js, j => j.DeadLettered ? 1 : 0, "");
        sb.Append("# HELP peoplehub_job_last_success_age_seconds Seconds since the job's last successful run in this process; no series until a success is recorded after start.").Append('\n');
        sb.Append("# TYPE peoplehub_job_last_success_age_seconds gauge").Append('\n');
        foreach (var j in js.Where(j => j.LastSuccessAgeSeconds != null))
            sb.Append("peoplehub_job_last_success_age_seconds{job=\"").Append(Escape(j.Name)).Append("\"} ").Append(j.LastSuccessAgeSeconds!.Value.ToString("0.##", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("# EOF\n");
        return sb.ToString();
    }

    static void Family(StringBuilder sb, string name, string type, string help, List<RouteMetric> rs, Func<RouteMetric, double> value, string suffix)
    {
        sb.Append("# HELP ").Append(name).Append(' ').Append(help).Append('\n');
        sb.Append("# TYPE ").Append(name).Append(' ').Append(type).Append('\n');
        foreach (var r in rs)
            sb.Append(name).Append(suffix).Append("{route=\"").Append(Escape(r.Route)).Append("\"} ").Append(value(r).ToString("0.##", CultureInfo.InvariantCulture)).Append('\n');
    }

    static void JobFamily(StringBuilder sb, string name, string type, string help, List<JobMetric> js, Func<JobMetric, double> value, string suffix)
    {
        sb.Append("# HELP ").Append(name).Append(' ').Append(help).Append('\n');
        sb.Append("# TYPE ").Append(name).Append(' ').Append(type).Append('\n');
        foreach (var j in js)
            sb.Append(name).Append(suffix).Append("{job=\"").Append(Escape(j.Name)).Append("\"} ").Append(value(j).ToString("0.##", CultureInfo.InvariantCulture)).Append('\n');
    }

    static string Escape(string v) => v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
}
