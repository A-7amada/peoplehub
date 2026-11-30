using System.Text;
using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Domain.Entities;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
/// <summary>NEW-05 year-rollover run with preview and CSV report for the current company. Illustrative, not legally validated.</summary>
public class LeaveRolloverController(Loc loc, LeaveRollover svc) : BaseController(loc)
{
 public async Task<IActionResult> Index(int? year)
 {
  Response.Headers.CacheControl = "no-store, private";
  var y = year ?? DateTime.UtcNow.Year; ViewBag.Year = y;
  try { return View(await svc.PreviewAsync(y)); } catch (DomainException) { return Forbid(); }
 }
 [RequireStepUp, HttpPost] public Task<IActionResult> Run(int year) => Do(() => svc.RunAsync(year), "msg.saved", () => RedirectToAction(nameof(Index), new { year }));
 public async Task<IActionResult> Csv(int year)
 {
  try { var rows = await svc.PreviewAsync(year); Response.Headers.CacheControl = "no-store, private"; return File(Encoding.UTF8.GetBytes(LeaveRollover.Csv(rows)), "text/csv", $"leave-rollover-{year}.csv"); } catch (DomainException) { return Forbid(); }
 }
}
