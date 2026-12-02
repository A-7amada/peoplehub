using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Operations;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Web.Controllers;
namespace PeopleHub.Tests;

/// <summary>PH1-011 part 2: per-job OpenMetrics series (TC-PH1-011-2-1) and the alert-rules document (TC-PH1-011-2-2). SQLite only.</summary>
public class JobOpenMetricsTests
{
    static async Task<AppDbContext> Open(){var d=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);await d.Database.OpenConnectionAsync();await d.Database.EnsureCreatedAsync();return d;}
    static MetricsController Ctl(AppDbContext d,JobMetrics jm,AppClock clock)
    {
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["METRICS_TOKEN"]="s3cret"}).Build();
        var c=new MetricsController(new RequestMetrics(),new ScheduledJobs(d,clock),jm,clock,cfg){ControllerContext=new ControllerContext{HttpContext=new Microsoft.AspNetCore.Http.DefaultHttpContext()}};
        c.Request.Headers.Authorization="Bearer s3cret";
        return c;
    }
    [Fact]public void RecorderCountsRunsFailuresAndLastSuccess()
    {
        var jm=new JobMetrics();var t=new DateTime(2026,12,2,10,0,0,DateTimeKind.Utc);
        jm.RecordRun("J1",false,t);jm.RecordRun("J1",true,t.AddMinutes(5));jm.RecordRun("J2",true,t);
        var s=jm.Snapshot();
        var j1=s.Single(x=>x.Name=="J1");Assert.Equal(2,j1.Runs);Assert.Equal(1,j1.Failures);Assert.Equal(t.AddMinutes(5),j1.LastSuccessUtc);
        var j2=s.Single(x=>x.Name=="J2");Assert.Equal(0,j2.Failures);Assert.Equal(t,j2.LastSuccessUtc);
    }
    /// <summary>TC-PH1-011-2-1: after a forced failure the OpenMetrics output contains the per-job run, failure, consecutive-failure and dead-letter series.</summary>
    [Fact]public async Task ForcedFailureProducesPerJobSeries()
    {
        await using var d=await Open();var jm=new JobMetrics();var clock=new AppClock(TimeProvider.System);var jobs=new ScheduledJobs(d,clock);
        Assert.True(await jobs.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));
        await jobs.CompleteAsync("J1",new InvalidOperationException("boom"));
        jm.RecordRun("J1",false,clock.UtcNow);
        var r=Assert.IsType<ContentResult>(await Ctl(d,jm,clock).Scrape());
        Assert.Contains("peoplehub_job_runs_total{job=\"J1\"} 1",r.Content);
        Assert.Contains("peoplehub_job_failures_total{job=\"J1\"} 1",r.Content);
        Assert.Contains("peoplehub_job_consecutive_failures{job=\"J1\"} 1",r.Content);
        Assert.Contains("peoplehub_job_deadlettered{job=\"J1\"} 0",r.Content);
    }
    [Fact]public async Task DeadLetteredJobRendersGaugeOneAndSuccessAgeAppearsAfterSuccess()
    {
        await using var d=await Open();var jm=new JobMetrics();var clock=new AppClock(TimeProvider.System);var jobs=new ScheduledJobs(d,clock);
        for(var i=0;i<5;i++){Assert.True(await jobs.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));await jobs.CompleteAsync("J1",new InvalidOperationException("boom"));jm.RecordRun("J1",false,clock.UtcNow);}
        var r=Assert.IsType<ContentResult>(await Ctl(d,jm,clock).Scrape());
        Assert.Contains("peoplehub_job_consecutive_failures{job=\"J1\"} 5",r.Content);
        Assert.Contains("peoplehub_job_deadlettered{job=\"J1\"} 1",r.Content);
        Assert.DoesNotContain("peoplehub_job_last_success_age_seconds{job=",r.Content);
        Assert.True(await jobs.RequeueAsync("J1"));
        Assert.True(await jobs.TryClaimAsync("J1",TimeSpan.FromMinutes(1)));
        await jobs.CompleteAsync("J1",null);jm.RecordRun("J1",true,clock.UtcNow);
        r=Assert.IsType<ContentResult>(await Ctl(d,jm,clock).Scrape());
        Assert.Contains("peoplehub_job_deadlettered{job=\"J1\"} 0",r.Content);
        Assert.Matches(new Regex(@"peoplehub_job_last_success_age_seconds\{job=""J1""\} [0-9]"),r.Content);
    }
    static string Find(string name){var d=new DirectoryInfo(AppContext.BaseDirectory);while(d!=null&&!File.Exists(Path.Combine(d.FullName,"docs",name)))d=d.Parent;Assert.NotNull(d);return Path.Combine(d!.FullName,"docs",name);}
    /// <summary>TC-PH1-011-2-2: every metric named in docs/ALERTS.md is emitted by the formatter (test parses ALERTS.md).</summary>
    [Fact]public void EveryMetricNamedInAlertsDocIsEmitted()
    {
        var text=File.ReadAllText(Find("ALERTS.md"));
        var named=Regex.Matches(text,@"(?m)^- metric:\s*([a-z0-9_]+)\s*$").Select(m=>m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(named);
        var routes=new[]{new RouteMetric("Home/Index",5,1,0,10.5,20.25)};
        var jobs=new[]{new JobMetric("J1",7,2,2,false,3600.5)};
        var output=OpenMetricsFormatter.Render(routes,jobs);
        var missing=named.Where(n=>!output.Contains(n)).ToList();
        Assert.True(missing.Count==0,"Metrics named in docs/ALERTS.md but not emitted by the formatter: "+string.Join(", ",missing));
    }
}
