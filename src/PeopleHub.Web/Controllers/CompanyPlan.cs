using Microsoft.AspNetCore.Mvc;
using PeopleHub.Domain.Entities;
using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Web.Services;
namespace PeopleHub.Web.Controllers;
/// <summary>US-SUB-010: a company reads its own plan and monthly usage only. No prices, no invoices.</summary>
public class CompanyPlanController(Loc loc, IRepository repo, ITenantContext tenant, ICurrentUser me) : BaseController(loc)
{
 public async Task<IActionResult> Index()
 {
  Response.Headers.CacheControl = "no-store, private";
  try { return View(await CompanyBillingView.GetAsync(repo, tenant, me)); }
  catch (DomainException) { return Forbid(); }
 }
}
