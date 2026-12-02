namespace PeopleHub.Application.Modules.Operations;

/// <summary>In-process per-job counters (PH1-011): failed runs and the last successful run time per job. Runs and the dead-letter state are persisted on ScheduledJobState and read from there at render time; failures-total and last-success are kept here like the request metrics, so they reset when the free-tier host restarts (documented limitation).</summary>
public record JobMetricSample(string Name, long Runs, long Failures, DateTime? LastSuccessUtc);

public class JobMetrics
{
    private sealed class Counter { public long Runs, Failures; public DateTime? LastSuccessUtc; }
    private readonly object gate = new();
    private readonly Dictionary<string, Counter> jobs = [];

    public void RecordRun(string name, bool succeeded, DateTime utc)
    {
        lock (gate)
        {
            if (!jobs.TryGetValue(name, out var c)) jobs[name] = c = new();
            c.Runs++;
            if (succeeded) c.LastSuccessUtc = utc;
            else c.Failures++;
        }
    }

    public List<JobMetricSample> Snapshot()
    {
        lock (gate) return jobs.Select(x => new JobMetricSample(x.Key, x.Value.Runs, x.Value.Failures, x.Value.LastSuccessUtc)).ToList();
    }
}
