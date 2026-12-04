using Microsoft.AspNetCore.Mvc;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Employees;
using PeopleHub.Application.Modules.Organization;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Application.Modules.Reporting;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Web.Services;

namespace PeopleHub.Web.Controllers;

/// <summary>MIS-001..006: employee missions (المأموريات).</summary>
public class MissionsController(Loc loc, MissionService svc, ApprovalService approvals, AppClock clock, ICurrentUser me, AttachmentService files, OrgService org, EmployeeService employees) : BaseController(loc)
{
    public async Task<IActionResult> Index(int? employeeId, int? departmentId, DateTime? from, DateTime? to, RequestStatus? status)
    {
        ViewBag.Today = clock.Today; ViewBag.Rules = await svc.RulesAsync();
        ViewBag.Manager = me.Can(Perm.AttManage);
        ViewBag.Filter = (employeeId, departmentId, from, to, status);
        var rows = await svc.ListAsync(employeeId, departmentId, from, to, status);
        ViewBag.Rows = rows;
        if (me.Can(Perm.AttManage)) { ViewBag.Depts = await org.DepartmentsAsync(); ViewBag.Emps = (await employees.SearchAsync(new EmployeeFilter(null, null, null, null))).Where(e => e.IsWorking).ToList(); }
        var mine = (await approvals.ListAsync("Mission", null, false)).Where(r => r.Employee.Id == me.EmployeeId).ToList();
        return View(mine);
    }

    [HttpPost]
    public async Task<IActionResult> Request(DateTime start, DateTime end, string? destination, string? purpose, string? part, IFormFile? file)
    {
        var bytes = await FileBytes(file);
        return await Do(() => { var (tok, nm) = files.Save(file?.FileName, bytes); return svc.RequestAsync(start, end, destination, purpose, part, tok, nm); }, "msg.requestSent", () => RedirectToAction(nameof(Index)));
    }

    [HttpPost]
    public Task<IActionResult> HrEnter(int employeeId, DateTime start, DateTime end, string? destination, string? purpose, string? part, string? reason)
        => Do(() => svc.HrEnterAsync(employeeId, start, end, destination, purpose, part, reason), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> CancelApproved(int id, string? reason) => Do(() => svc.CancelApprovedAsync(id, reason), "msg.saved", () => RedirectToAction(nameof(Index)));

    [HttpPost]
    public Task<IActionResult> Settings(decimal allowancePerDay, bool allowRetroactive, bool allowHalfDay, bool countsAsOvertime)
        => Do(() => svc.SetRulesAsync(allowancePerDay, allowRetroactive, allowHalfDay, countsAsOvertime), "msg.saved", () => RedirectToAction(nameof(Index)));

    public async Task<IActionResult> Export(string format = "xlsx", int? employeeId = null, int? departmentId = null, DateTime? from = null, DateTime? to = null, RequestStatus? status = null)
    {
        var rows = await svc.ListAsync(employeeId, departmentId, from, to, status);
        var t = new ReportTable("missions", MissionService.ExportRows(rows, L.IsAr)[0], MissionService.ExportRows(rows, L.IsAr).Skip(1).ToList());
        return format == "csv" ? File(System.Text.Encoding.UTF8.GetBytes(ReportService.ToCsv(t)), "text/csv", "missions.csv")
            : File(XlsxWriter.Build(t.Key, t.Columns, t.Rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "missions.xlsx");
    }
}
