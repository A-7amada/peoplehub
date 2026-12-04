using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Domain.Entities;
using PeopleHub.Application.Modules.Operations;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
/// <summary>US-PH3-001 integration catalog and administration. Metadata only, no secrets.</summary>
public class IntegrationsController(Loc loc, IntegrationRegistry svc, LedgerHubService ledger) : BaseController(loc)
{
 public async Task<IActionResult> Index()
 {
  Response.Headers.CacheControl = "no-store, private";
  try { ViewBag.Rows = await svc.ListAsync(); ViewBag.Ledger = await ledger.ConnectionAsync(); ViewBag.Mappings = await ledger.MappingsAsync(); ViewBag.Postings = await ledger.PostingsAsync(); } catch (DomainException) { return Forbid(); }
  return View();
 }
 // US-D2: LedgerHub link administration. Pair shows the one-time code to LedgerHub once; the key and secret are never displayed.
 [HttpPost] public Task<IActionResult> Pair(string baseUrl, string companyId, string code) => Do(() => ledger.PairAsync(baseUrl, companyId, code), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> LedgerStatus(bool enabled) => Do(() => ledger.SetEnabledAsync(enabled), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> SetMapping(string component, string accountCode) => Do(() => ledger.SetMappingAsync(component, accountCode), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> DeleteMapping(int id) => Do(() => ledger.DeleteMappingAsync(id), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public async Task<IActionResult> SyncEmployees()
 {
  try { var n = await ledger.SyncAllEmployeesAsync(); TempData["ok"] = L.IsAr ? $"تمت جدولة مزامنة {n} موظفاً" : $"Queued sync for {n} employees"; } catch (DomainException) { return Forbid(); }
  return RedirectToAction(nameof(Index));
 }
 [HttpPost] public async Task<IActionResult> PostRun(int runId)
 {
  try
  {
   var run = await ledger.LoadRunForPostingAsync(runId);
   if (run == null) { TempData["err"] = "err.notFound"; return RedirectToAction(nameof(Index)); }
   var p = await ledger.PostPayrollRunAsync(run, throwOnMappingMissing: false, User.Identity?.Name ?? "admin");
   TempData["ok"] = L.IsAr ? $"حالة الترحيل: {p.Status}" : $"Posting status: {p.Status}";
  } catch (DomainException) { return Forbid(); }
  return RedirectToAction(nameof(Index));
 }
 [HttpPost] public Task<IActionResult> Register(string name, string purpose, string owner, string version, string authMethod, string? credentialRef) => Do(() => svc.RegisterAsync(name, purpose, owner, version, authMethod, credentialRef), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Status(int id, bool enabled) => Do(() => svc.SetStatusAsync(id, enabled), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Rotated(int id, string credentialRef) => Do(() => svc.RecordRotationAsync(id, credentialRef), "msg.saved", () => RedirectToAction(nameof(Index)));
}

/// <summary>US-PH1-005 retention schedule and legal hold. Review list only: nothing is deleted.</summary>
public class RetentionController(Loc loc, RetentionReview svc) : BaseController(loc)
{
 public async Task<IActionResult> Index()
 {
  Response.Headers.CacheControl = "no-store, private";
  try { ViewBag.Rules = await svc.RulesAsync(); ViewBag.Holds = await svc.HoldsAsync(); ViewBag.Review = await svc.ReviewListAsync(); } catch (DomainException) { return Forbid(); }
  return View();
 }
 [HttpPost] public Task<IActionResult> Rule(string category, int months) => Do(() => svc.SetRuleAsync(category, months), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Hold(int employeeId, string reason) => Do(() => svc.PlaceHoldAsync(employeeId, reason), "msg.saved", () => RedirectToAction(nameof(Index)));
 [HttpPost] public Task<IActionResult> Release(int id, string reason) => Do(() => svc.ReleaseHoldAsync(id, reason), "msg.saved", () => RedirectToAction(nameof(Index)));
}
