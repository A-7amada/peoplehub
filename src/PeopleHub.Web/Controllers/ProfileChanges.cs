using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Domain.Entities;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
/// <summary>US-PH2-016 personal-information changes with a configurable review rule.</summary>
public class ProfileChangesController(Loc loc, ProfileChanges svc, ICurrentUser me) : BaseController(loc)
{
 public async Task<IActionResult> Index()
 {
  Response.Headers.CacheControl = "no-store, private";
  ViewBag.Mode = await svc.ModeAsync(); ViewBag.Hr = me.Can(Perm.EmpManage); ViewBag.Admin = me.Can(Perm.AdmSettings); ViewBag.HasEmployee = me.EmployeeId != null;
  return View(await svc.ListAsync());
 }
 [HttpPost] public Task<IActionResult> Request(string field, string newValue) => Do(() => svc.RequestAsync(field, newValue), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Decide(int id, bool approve, string note) => Do(() => svc.DecideAsync(id, approve, note), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Mode(string mode) => Do(() => svc.SetModeAsync(mode), "msg.saved", () => RedirectToAction(nameof(Index)));
}
