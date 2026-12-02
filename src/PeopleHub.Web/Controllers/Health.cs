using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PeopleHub.Infrastructure.Persistence;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Operations;
using PeopleHub.Domain.Entities;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
[AllowAnonymous]
public class HealthController(AppDbContext db):Controller
{
 [HttpGet("/health/live")]public IActionResult Live()=>Content("alive","text/plain");
 [HttpGet("/health/ready")]public async Task<IActionResult> Ready(){using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));try{return await db.Database.CanConnectAsync(timeout.Token)?Content("ready","text/plain"):StatusCode(503,"not ready");}catch{return StatusCode(503,"not ready");}}
}
public class DiagnosticsController(Loc loc,RequestMetrics metrics,OperationsProjection ops,ScheduledJobs jobs):BaseController(loc)
{
 [RequirePerm(Perm.AdmSettings)]public async Task<IActionResult> Index(){ViewBag.Ops=await ops.SnapshotAsync();ViewBag.Jobs=await jobs.ListAsync();ViewBag.Files=await ops.StoredFilesAsync();return View(metrics.Snapshot());}
 /// <summary>PH1-010: an authorized operator requeues a dead-lettered job; step-up as for other admin actions.</summary>
 [HttpPost][RequirePerm(Perm.AdmSettings)][RequireStepUp]public async Task<IActionResult> RequeueJob(string name){await jobs.RequeueAsync(name);return RedirectToAction(nameof(Index));}
}

/// <summary>OpenTelemetry-compatible metrics scrape endpoint. Off unless METRICS_TOKEN is configured (then 404); with a token it needs "Authorization: Bearer &lt;token&gt;". PH1-011: next to the request metrics it renders per-job series composed from the persisted run records (runs, consecutive failures, dead-letter) and the in-process job counters (failures total, last-success age).</summary>
[AllowAnonymous]
public class MetricsController(RequestMetrics metrics,ScheduledJobs jobs,JobMetrics jobMetrics,AppClock clock,IConfiguration config):Controller
{
 [HttpGet("/metrics")]public async Task<IActionResult> Scrape()
 {
  var token=config["METRICS_TOKEN"];
  if(string.IsNullOrEmpty(token))return NotFound();
  var header=Request.Headers.Authorization.ToString();
  var given=header.StartsWith("Bearer ",StringComparison.Ordinal)?header[7..]:"";
  var ok=System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(given),System.Text.Encoding.UTF8.GetBytes(token));
  if(!ok)return Unauthorized();
  var persisted=await jobs.ListAsync();
  var samples=jobMetrics.Snapshot().ToDictionary(x=>x.Name,StringComparer.Ordinal);
  var now=clock.UtcNow;
  var jm=persisted.Select(p=>{samples.TryGetValue(p.Name,out var s);return new JobMetric(p.Name,p.RunCount,s?.Failures??0,p.ConsecutiveFailures,p.DeadLettered,s?.LastSuccessUtc==null?null:Math.Max(0,(now-s.LastSuccessUtc.Value).TotalSeconds));}).ToList();
  return Content(OpenMetricsFormatter.Render(metrics.Snapshot(),jm),"application/openmetrics-text; version=1.0.0; charset=utf-8");
 }
}
