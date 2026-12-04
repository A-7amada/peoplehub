using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Web.Services;

namespace PeopleHub.Web.Controllers;

/// <summary>US-RW-001..004: remote work (العمل عن بعد): policy, requests (days or weekly pattern), approval, HR entry, eligibility overrides.</summary>
public class RemoteWorkController(Loc loc, RemoteWorkService svc, ApprovalService approvals, AppClock clock, ICurrentUser me, OrgService org, EmployeeService employees) : BaseController(loc)
{
    public async Task<IActionResult> Index(int? employeeId, int? departmentId, DateTime? from, DateTime? to, RequestStatus? status)
    {
        ViewBag.Today = clock.Today; ViewBag.Rules = await svc.RulesAsync(); ViewBag.GpsConsent = await svc.GpsConsentAsync();
        ViewBag.Manager = me.Can(Perm.AttManage);
        ViewBag.Filter = (employeeId, departmentId, from, to, status);
        ViewBag.Rows = await svc.ListAsync(employeeId, departmentId, from, to, status);
        if (me.Can(Perm.AttManage)) { ViewBag.Depts = await org.DepartmentsAsync(); ViewBag.Emps = (await employees.SearchAsync(new EmployeeFilter(null, null, null, null))).Where(e => e.IsWorking).ToList(); ViewBag.Eligibility = await svc.EligibilityAsync(); }
        var mine = (await approvals.ListAsync("Remote", null, false)).Where(r => r.Employee.Id == me.EmployeeId).ToList();
        return View(mine);
    }

    [HttpPost]
    public Task<IActionResult> Request(DateTime start, DateTime end, string? weekDays, string? reason)
        => Do(() => svc.RequestAsync(start, end, weekDays, reason), "msg.requestSent", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> CancelDay(int requestId, int dayId)
        => Do(() => svc.CancelDayAsync(requestId, dayId), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> HrEnter(int employeeId, DateTime start, DateTime end, string? weekDays, string? reason, string? entryReason)
        => Do(() => svc.HrEnterAsync(employeeId, start, end, weekDays, reason, entryReason), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> CancelApproved(int id, string? reason) => Do(() => svc.CancelApprovedAsync(id, reason), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> Settings(bool enabled, int maxDaysPerMonth, string[]? employmentTypes, bool approvalNeeded, int noticeDays, bool allowSameDay, bool requireCheckInOut, bool overtimeOnRemote,
        RemoteProofMode proofMode = RemoteProofMode.None, string? allowedIps = null, double? gpsLat = null, double? gpsLon = null, int gpsRadiusM = 500, bool keepRawLocation = false, int locationRetentionDays = 30)
        => Do(() => svc.SetRulesAsync(enabled, maxDaysPerMonth, employmentTypes == null ? null : string.Join(',', employmentTypes), approvalNeeded, noticeDays, allowSameDay, requireCheckInOut, overtimeOnRemote, proofMode, allowedIps, gpsLat, gpsLon, gpsRadiusM, keepRawLocation, locationRetentionDays), "msg.saved", () => RedirectToAction(nameof(Index)));

    /// <summary>US-RW-008b: GPS consent screen (AR/EN). Shown only in GPS proof mode.</summary>
    public async Task<IActionResult> Consent()
    {
        ViewBag.Rules = await svc.RulesAsync(); ViewBag.Consent = await svc.GpsConsentAsync();
        return View();
    }

    [HttpPost]
    public Task<IActionResult> ConsentGps() => Do(() => svc.ConsentGpsAsync(), "msg.saved", () => RedirectToAction(nameof(Consent)));

    [HttpPost]
    public Task<IActionResult> RevokeGps() => Do(() => svc.RevokeGpsAsync(), "msg.saved", () => RedirectToAction(nameof(Consent)));

    [HttpPost]
    public Task<IActionResult> GrantEligibility(int employeeId, int maxDaysPerMonth, string? reason)
        => Do(() => svc.GrantEligibilityAsync(employeeId, maxDaysPerMonth, reason), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> RevokeEligibility(int id, string? reason)
        => Do(() => svc.RevokeEligibilityAsync(id, reason), "msg.saved", () => RedirectToAction(nameof(Index)));

    public async Task<IActionResult> Export(string format = "xlsx", int? employeeId = null, int? departmentId = null, DateTime? from = null, DateTime? to = null, RequestStatus? status = null)
    {
        var rows = await svc.ListAsync(employeeId, departmentId, from, to, status);
        var t = new ReportTable("remotework", RemoteWorkService.ExportRows(rows, L.IsAr)[0], RemoteWorkService.ExportRows(rows, L.IsAr).Skip(1).ToList());
        return format == "csv" ? File(System.Text.Encoding.UTF8.GetBytes(ReportService.ToCsv(t)), "text/csv", "remotework.csv")
            : File(XlsxWriter.Build(t.Key, t.Columns, t.Rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "remotework.xlsx");
    }
}
