using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Leave;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
/// <summary>US-PH2-003: balances approaching expiry and controlled retroactive recalculation (LeaveAdmin).</summary>
public class LeaveBalancesController(Loc loc, LeaveBalanceTools svc, IRepository repo, AppClock clock) : BaseController(loc)
{
 public async Task<IActionResult> Index(int? days)
 {
  Response.Headers.CacheControl = "no-store, private";
  try
  {
   ViewBag.Days = days ?? LeaveBalanceTools.WarnDays; ViewBag.Types = await repo.ToListAsync(repo.Query<LeaveType>().Where(t => t.DeductsBalance).OrderBy(t => t.Id)); ViewBag.Year = clock.Today.Year;
   return View(await svc.ExpiringAsync(days ?? LeaveBalanceTools.WarnDays));
  }
  catch (DomainException) { return Forbid(); }
 }
 /// <summary>Preview (apply=false, no step-up) of a retroactive recalculation.</summary>
 [HttpPost]
 public async Task<IActionResult> Preview(int typeId, int year)
 {
  try { return View("Recalc", await svc.RecalcAsync(typeId, year, false, null)); }
  catch (DomainException ex) { TempData["err"] = L[ex.Message]; return RedirectToAction(nameof(Index)); }
 }
 [HttpPost, RequireStepUp]
 public Task<IActionResult> Apply(int typeId, int year, string? reason) => Do(() => svc.RecalcAsync(typeId, year, true, reason), "msg.saved", () => RedirectToAction(nameof(Index)));
}
