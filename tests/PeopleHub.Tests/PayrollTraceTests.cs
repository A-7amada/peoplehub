using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Modules.Attendance;
using PeopleHub.Application.Modules.Payroll;
using PeopleHub.Application.Modules.Requests;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>US-D1-001..005: calculation trace on PayrollLine (stored at run time), explained payslip, what-if simulator.</summary>
public class PayrollTraceTests
{
    class User(string email, int emp = 6, string perm = Perm.PayView) : ICurrentUser { public string Email => email; public int? EmployeeId => emp; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => true; public bool Can(string p) => p == perm || perm == "all"; }
    static async Task<AppDbContext> Db() { var d = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options); await d.Database.OpenConnectionAsync(); await d.Database.MigrateAsync(); await SeedData.InitializeAsync(d, "Admin123!", "Demo123!", new DateTime(2026, 11, 24)); return d; }
    static AttendanceService Att(AppDbContext d, ICurrentUser u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, new AccessScope(d, u), u, a, n, c, new WorkflowService(d, u, a)); }
    static PayrollService Pay(AppDbContext d, ICurrentUser u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); var n = new NotificationService(d, u, c); return new(d, u, a, n, Att(d, u), c); }
    static PayrollSimulator Sim(AppDbContext d, ICurrentUser u) { var c = new AppClock(TimeProvider.System); var a = new AuditService(d, u, c); return new(d, u, a, Att(d, u), c); }
    static async Task CleanMonth(AppDbContext d, int emp, int year, int month)
    {
        d.RemoveRange(d.Set<AttendanceRecord>().Where(r => r.EmployeeId == emp && r.Date.Year == year && r.Date.Month == month));
        d.RemoveRange(d.Set<LeaveRequest>().Where(r => r.EmployeeId == emp && r.StartDate.Year == year && r.StartDate.Month == month));
        d.RemoveRange(d.Set<Holiday>().Where(h => h.Date.Year == year && h.Date.Month == month)); await d.SaveChangesAsync();
    }

    // TC-D1-001: trace sums equal the line totals for every employee of a run
    [Fact] public async Task TraceTotalsEqualLineTotalsForEveryEmployee()
    {
        await using var d = await Db(); var u = new User("pay@example.local", 8, "all");
        var run = await Pay(d, u).CreateAsync(2026, 3);
        var lines = await d.Set<PayrollLine>().Where(l => l.RunId == run).ToListAsync();
        Assert.True(lines.Count >= 15);
        foreach (var l in lines)
        {
            var t = PayrollTrace.FromJson(l.TraceJson); Assert.NotNull(t);
            Assert.Equal(l.Gross, t!.Sum(PayrollTrace.EarningKeys));
            Assert.Equal(l.TotalDeductions, t.Sum(PayrollTrace.DeductionKeys));
            Assert.Equal(l.Net, t.Sum(PayrollTrace.EarningKeys) - t.Sum(PayrollTrace.DeductionKeys));
            Assert.Equal("EG", t.Pack);
        }
    }

    // TC-D1-002: the trace is stored at run time; a locked run shows the stored trace, never a recomputation
    [Fact] public async Task LockedRunKeepsTheStoredTrace()
    {
        await using var d = await Db(); var u = new User("pay@example.local", 8, "all");
        var run = await Pay(d, u).CreateAsync(2026, 3);
        var l = await d.Set<PayrollLine>().FirstAsync(x => x.RunId == run && x.EmployeeId == 6);
        Assert.False(string.IsNullOrEmpty(l.TraceJson));
        var stored = l.TraceJson;
        (await d.Set<PayrollRun>().FindAsync(run))!.Status = PayrollStatus.Finalized; await d.SaveChangesAsync();
        d.ChangeTracker.Clear();
        var reread = await d.Set<PayrollLine>().AsNoTracking().FirstAsync(x => x.RunId == run && x.EmployeeId == 6);
        Assert.Equal(stored, reread.TraceJson);
        var slip = await Pay(d, new User("emp@example.local", 6, "none")).SlipAsync(l.Id); // own payslip of a locked run
        Assert.Equal(stored, slip.Line.TraceJson);
    }

    // TC-D1-003: tax slices add up to the annual tax at every bracket edge
    [Theory]
    [InlineData(40000)] [InlineData(55000)] [InlineData(70000)] [InlineData(200000)] [InlineData(400000)] [InlineData(600000)]
    public void TaxSlicesMatchAnnualTaxAtBracketEdges(decimal annualEdge)
    {
        ICountryPack pack = EgyptPack.Y2026;
        // find a basic whose annual taxable lands exactly on the edge (allowances 0, no absence/late)
        decimal BasicFor(decimal target)
        {
            for (var b = 0m; b < 500000m; b += 0.5m)
            {
                var ins = PayrollCalculator.InsuranceOf(b, pack);
                if ((b - ins - pack.AnnualExemption / 12m) * 12m >= target) return b;
            }
            throw new Exception("unreachable");
        }
        var basic = BasicFor(annualEdge);
        var line = new PayrollLine();
        var trace = PayrollCalculator.ApplyTraced(line, new(basic, 0, 0, 0, 0, 0, 0, 0, 0), pack);
        var tax = trace["tax"]!; Assert.NotNull(tax.Slices);
        var sliceSum = tax.Slices!.Skip(1).Sum(s => s.Amount); // slice 0 is the taxable derivation
        var annual = Math.Max(0, line.Gross - line.AbsenceDeduction - line.LateDeduction - line.Insurance - pack.AnnualExemption / 12m) * 12m;
        Assert.True(annual >= annualEdge);
        Assert.Equal(PayrollCalculator.AnnualTax(annual, pack), sliceSum, 4);
        Assert.Equal(line.Tax, tax.Result);
    }

    // TC-D1-004: insurance below the floor and above the cap
    [Fact] public void InsuranceTraceShowsFloorAndCap()
    {
        ICountryPack pack = EgyptPack.Y2026;
        var low = PayrollCalculator.ApplyTraced(new PayrollLine(), new(2000, 0, 0, 0, 0, 0, 0, 0, 0), pack);
        Assert.Equal(PayrollCalculator.Round(pack.InsuranceMin * pack.InsuranceRate), low["insurance"]!.Result);
        Assert.Contains(low["insurance"]!.Slices!, s => s.Text.Contains("floor"));
        var high = PayrollCalculator.ApplyTraced(new PayrollLine(), new(100000, 0, 0, 0, 0, 0, 0, 0, 0), pack);
        Assert.Equal(PayrollCalculator.Round(pack.InsuranceCap * pack.InsuranceRate), high["insurance"]!.Result);
        Assert.Contains(high["insurance"]!.Slices!, s => s.Text.Contains("cap"));
    }

    // TC-D1-005: employee A cannot open employee B's payslip
    [Fact] public async Task EmployeeCannotOpenAnothersSlip()
    {
        await using var d = await Db(); var admin = new User("pay@example.local", 8, "all");
        var run = await Pay(d, admin).CreateAsync(2026, 3);
        (await d.Set<PayrollRun>().FindAsync(run))!.Status = PayrollStatus.Finalized; await d.SaveChangesAsync();
        var l = await d.Set<PayrollLine>().FirstAsync(x => x.RunId == run && x.EmployeeId == 6);
        await Assert.ThrowsAsync<DomainException>(() => Pay(d, new User("b@example.local", 7, "none")).SlipAsync(l.Id));
        var own = await Pay(d, new User("a@example.local", 6, "none")).SlipAsync(l.Id); Assert.Equal(l.Id, own.Line.Id);
    }

    // TC-D1-006: the simulator never writes to run, line or snapshot tables; the request itself is audited
    [Fact] public async Task SimulatorLeavesTablesUnchangedAndIsAudited()
    {
        await using var d = await Db(); var admin = new User("hr@example.local", 8, "all");
        await Assert.ThrowsAsync<DomainException>(() => Sim(d, admin).RunAsync(new(6, 2026, 3, 10, 0, 0, 0))); // off by default
        await Sim(d, admin).SetEnabledAsync(true);
        (int, int, int) counts() => (d.Set<PayrollRun>().Count(), d.Set<PayrollLine>().Count(), d.Set<PayrollCalculationSnapshot>().Count());
        var before = counts();
        var res = await Sim(d, admin).RunAsync(new(6, 2026, 3, 10, 500, 1, 200));
        Assert.Equal(before, counts());
        Assert.True(res.After.Net != res.Before.Net || res.After.Gross != res.Before.Gross);
        Assert.True(await d.Set<AuditLog>().AnyAsync(a => a.Action == "Simulate" && a.Details.Contains("raise 10")));
    }

    // TC-D1-007: the simulator with no changes equals a real run on the same inputs
    [Fact] public async Task SimulatorEqualsRealRunOnSameInputs()
    {
        await using var d = await Db(); var admin = new User("hr@example.local", 8, "all");
        await CleanMonth(d, 6, 2026, 4);
        await Sim(d, admin).SetEnabledAsync(true);
        var res = await Sim(d, admin).RunAsync(new(6, 2026, 4, 0, 0, 0, 0));
        var run = await Pay(d, admin).CreateAsync(2026, 4);
        var l = await d.Set<PayrollLine>().FirstAsync(x => x.RunId == run && x.EmployeeId == 6);
        Assert.Equal(l.Gross, res.Before.Gross); Assert.Equal(l.TotalDeductions, res.Before.TotalDeductions); Assert.Equal(l.Net, res.Before.Net);
    }

    // TC-D1-008: mission days and allowance appear in the trace with no absence deduction for them
    [Fact] public async Task MissionDaysAppearInTraceWithoutAbsence()
    {
        await using var d = await Db(); var admin = new User("hr@example.local", 8, "all"); await CleanMonth(d, 6, 2026, 3);
        var e = (await d.Set<Employee>().FindAsync(6))!;
        var m = MissionRequest.Create(e, new DateTime(2026, 3, 1), new DateTime(2026, 3, 3), "Cairo", "Audit", null, new DateTime(2026, 2, 1), null);
        m.Status = RequestStatus.Approved; d.Add(m); await d.SaveChangesAsync();
        var run = await Pay(d, admin).CreateAsync(2026, 3);
        var l = await d.Set<PayrollLine>().FirstAsync(x => x.RunId == run && x.EmployeeId == 6);
        var t = PayrollTrace.FromJson(l.TraceJson)!;
        Assert.Equal(3, l.MissionDays); Assert.Equal(0, l.MissionAllowance); // allowance off by default
        Assert.Equal(0, t["missionAllowance"]!.Result);
        Assert.Contains("3", t["missionAllowance"]!.Inputs);
        var daily = l.Basic / 30m; Assert.Equal(PayrollCalculator.Round(l.AbsentDays * daily), t["absence"]!.Result);
    }

    // TC-D1-009: every new UI string has both languages (Arabic rendering and RTL rely on real translations, not key fallback)
    [Fact] public void NewStringsHaveBothLanguages()
    {
        var keys = new[] { "sim.title", "sim.sub", "sim.off", "sim.enable", "sim.disable", "sim.inputs", "sim.employee", "sim.department", "sim.raise", "sim.bonus", "sim.unpaid", "sim.allowance", "sim.run", "sim.result", "sim.before", "sim.after", "sim.netChange", "sim.traceAfter", "sim.deptResult", "sim.deptLine", "sim.estimate", "err.simulatorOff", "pay.experimental", "pay.why", "pay.trace.inputs", "pay.trace.formula", "pay.traceTitle", "pay.compare", "pay.thisMonth", "pay.compareSame", "pay.mission", "pay.component", "pay.amount", "pay.why.basic", "pay.why.allowances", "pay.why.bonus", "pay.why.absence", "pay.why.mission", "pay.why.overtime", "pay.why.late", "pay.why.advance", "pay.year", "pay.month", "att.days" };
        var loc = new PeopleHub.Web.Services.Loc();
        var old = System.Threading.Thread.CurrentThread.CurrentUICulture;
        try
        {
            foreach (var k in keys)
            {
                System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("en");
                var en = loc[k]; Assert.NotEqual(k, en);
                System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("ar");
                var ar = loc[k]; Assert.NotEqual(k, ar); Assert.NotEqual(en, ar);
            }
        }
        finally { System.Threading.Thread.CurrentThread.CurrentUICulture = old; }
    }

    // TC-D1-010: tenant isolation comes from the generic tenant filter; PayrollLine carries TenantId and the trace lives on it
    [Fact] public async Task PayrollLineTraceIsTenantOwned()
    {
        await using var d = await Db();
        Assert.NotNull(d.Model.FindEntityType(typeof(PayrollLine))!.FindProperty("TenantId"));
        Assert.NotNull(d.Model.FindEntityType(typeof(PayrollLine))!.FindProperty("TraceJson"));
    }
}
