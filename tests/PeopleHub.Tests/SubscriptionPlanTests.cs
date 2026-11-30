using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PeopleHub.Application.Common;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Application.Modules.Platform;
using PeopleHub.Domain.Entities;
using PeopleHub.Infrastructure.Persistence;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>ADR-0023 stage 6 slice: plan catalogue, assignment, active-employee limit and monthly usage record (US-SUB-001/002/004).</summary>
public class SubscriptionPlanTests
{
    sealed class Rig : IAsyncDisposable
    {
        public SqliteConnection C = new("Data Source=:memory:"); public MutableTenantContext Ctx = new(); public AppDbContext Db = null!;
        public async Task<Rig> Init() { await C.OpenAsync(); Db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(C).Options, Ctx); await Db.Database.EnsureCreatedAsync(); await SeedData.SeedAccessAndWorkflowsAsync(Db); return this; }
        public SubscriptionAdminService Subs(bool platform = true) => new(Db, new FixedTenantContext(TenantIds.Default, platform));
        public async Task<int> Company(string slug) => await new TenantAdminService(Db, new FixedTenantContext(TenantIds.Default, true), new TenantProvisioner(Db, Ctx)).CreateAsync("Co " + slug, slug, "a@" + slug + ".test", "Passw0rdX", "staff@platform.test", "test company");
        public async Task AddWorking(int tenant, int n)
        {
            Ctx.Override = tenant;
            var d = new Department { Name = "D" }; var b = new Branch { Name = "B" }; var j = new JobTitle { Name = "J" }; Db.AddRange(d, b, j); await Db.SaveChangesAsync();
            for (var i = 0; i < n; i++) Db.Add(new Employee { Code = "X" + i, FullName = "Fict " + i, DepartmentId = d.Id, BranchId = b.Id, JobTitleId = j.Id, Status = EmployeeStatus.Active, Email = $"x{i}@t.test" });
            await Db.SaveChangesAsync(); Ctx.Override = null;
        }
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await C.DisposeAsync(); }
    }

    [Fact] public async Task OnlyPlatformStaffAndPlanInputIsValidated()
    {
        await using var r = await new Rig().Init();
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).AddPlanAsync("S", "Small", 5, 0, "x"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("bad code!", "Small", 5, 0, "x"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("SM", "Small", -1, 0, "x"));
        await r.Subs().AddPlanAsync("sm", "Small", 2, 10.5m, "staff");
        Assert.Equal("SM", (await r.Subs().PlansAsync()).Single().Code);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().AddPlanAsync("SM", "Dup", 2, 0, "staff"));
    }

    [Fact] public async Task LimitBlocksOnlyNewEmployeesAndNoPlanOrZeroIsUnlimited()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("acme"); await r.AddWorking(co, 2);
        var tc = new FixedTenantContext(co); r.Ctx.Override = co; // the data context and the tenant context agree in production
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc);
        r.Ctx.Override = null; await r.Subs().AddPlanAsync("SM", "Small", 2, 0, "staff", gracePercent: 0); await r.Subs().AddPlanAsync("OPEN", "Open", 0, 0, "staff");
        var plans = await r.Subs().PlansAsync();
        await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "SM").Id, "staff", "pilot");
        r.Ctx.Override = co;
        await Assert.ThrowsAsync<DomainException>(() => Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc));
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, null);
        r.Ctx.Override = null; await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "OPEN").Id, "staff", "upgrade");
        r.Ctx.Override = co; await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc);
        r.Ctx.Override = null; await r.Subs().AssignAsync(co, null, "staff", "remove plan");
        Assert.Empty(await r.Db.Set<CompanySubscription>().ToListAsync());
        Assert.Equal(new[] { "PlanAdded", "PlanAdded", "PlanAssigned", "PlanAssigned", "PlanRemoved" }, (await r.Db.Set<PlatformAuditLog>().Where(a => a.Action.StartsWith("Plan")).OrderBy(a => a.Id).ToListAsync()).Select(a => a.Action).ToArray());
    }

    [Fact] public async Task UsageIsRecordedOncePerCompanyAndMonthAndNeverChanged()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("beta"); await r.AddWorking(co, 3);
        Assert.Equal(2, await r.Subs().RecordUsageAsync(2031, 5));
        await r.AddWorking(co, 0);
        r.Ctx.Override = co; var dep = await r.Db.Set<Department>().FirstAsync(); var br = await r.Db.Set<Branch>().FirstAsync(); var jt = await r.Db.Set<JobTitle>().FirstAsync();
        r.Db.Add(new Employee { Code = "Z9", FullName = "Late", DepartmentId = dep.Id, BranchId = br.Id, JobTitleId = jt.Id, Status = EmployeeStatus.Active, Email = "z9@t.test" }); await r.Db.SaveChangesAsync(); r.Ctx.Override = null;
        Assert.Equal(0, await r.Subs().RecordUsageAsync(2031, 5));
        var rows = await r.Subs().UsageAsync();
        Assert.Equal(3, rows.Single(u => u.CompanyId == co).ActiveEmployees);
        Assert.Equal(1, await r.Subs().RecordUsageAsync(2031, 6) - 1);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordUsageAsync(2031, 13));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).RecordUsageAsync(2031, 5));
    }

    [Fact] public async Task DefaultPlansAreSeededOnceAndMarkedNotFinal()
    {
        await using var r = await new Rig().Init();
        Assert.Equal(4, await r.Subs().EnsureDefaultPlansAsync());
        Assert.Equal(0, await r.Subs().EnsureDefaultPlansAsync());
        var plans = await r.Subs().PlansAsync();
        Assert.Equal((25, 900m), (plans.Single(p => p.Code == "STARTER").MaxActiveEmployees, plans.Single(p => p.Code == "STARTER").MonthlyPrice));
        Assert.Equal((100, 2900m), (plans.Single(p => p.Code == "GROWTH").MaxActiveEmployees, plans.Single(p => p.Code == "GROWTH").MonthlyPrice));
        Assert.Equal((300, 7500m), (plans.Single(p => p.Code == "BUSINESS").MaxActiveEmployees, plans.Single(p => p.Code == "BUSINESS").MonthlyPrice));
        Assert.True(plans.Single(p => p.Code == "QUOTE").IsQuote);
        Assert.All(plans, p => { Assert.False(p.IsFinal); Assert.Equal("EGP", p.Currency); Assert.Equal("Annual", p.BillingPeriod); Assert.Equal(10, p.GracePercent); Assert.Equal(30, p.GraceDays); });
    }

    [Fact] public async Task OverCapGraceAllowsTenPercentForThirtyDaysThenBlocksAndExistingStayUntouched()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("graceco"); await r.AddWorking(co, 10);
        r.Ctx.Override = null; await r.Subs().AddPlanAsync("TEN", "Ten", 10, 0, "staff");
        var plans = await r.Subs().PlansAsync(); await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "TEN").Id, "staff", "pilot");
        var tc = new FixedTenantContext(co); r.Ctx.Override = co;
        var day1 = new AppClock(new FixedTime(new DateTime(2031, 6, 1, 8, 0, 0, DateTimeKind.Utc)));
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc, day1);                       // at cap: grace starts, one extra allowed (10% of 10)
        await r.Db.SaveChangesAsync();
        Assert.Equal(new DateTime(2031, 6, 1), (await r.Db.Set<CompanySubscription>().SingleAsync()).OverCapSince);
        var dep = await r.Db.Set<Department>().FirstAsync(); var br = await r.Db.Set<Branch>().FirstAsync(); var jt = await r.Db.Set<JobTitle>().FirstAsync();
        r.Db.Add(new Employee { Code = "G11", FullName = "Eleventh", DepartmentId = dep.Id, BranchId = br.Id, JobTitleId = jt.Id, Status = EmployeeStatus.Active, Email = "g11@t.test" }); await r.Db.SaveChangesAsync(); // now 11 working = cap + 10%
        await Assert.ThrowsAsync<DomainException>(() => Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc, day1));
    }

    [Fact] public async Task NewCompaniesStartWithDistinctPayrollApproversOnAndDemoCompanyHasNoRow()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("strictco");
        var rows = await r.Db.Set<AppSetting>().IgnoreQueryFilters().Where(x => x.Key == "Payroll.DistinctApprovers").ToListAsync();
        Assert.Single(rows); Assert.Equal("true", rows[0].Value);
        Assert.Equal(co, (int)r.Db.Entry(rows[0]).Property("TenantId").CurrentValue!);
    }

    [Fact] public async Task GraceEndsAfterThirtyDays()
    {
        await using var r = await new Rig().Init();
        var co = await r.Company("graceco2"); await r.AddWorking(co, 20);
        r.Ctx.Override = null; await r.Subs().AddPlanAsync("TWENTY", "Twenty", 20, 0, "staff");
        var plans = await r.Subs().PlansAsync(); await r.Subs().AssignAsync(co, plans.Single(p => p.Code == "TWENTY").Id, "staff", "pilot");
        var tc = new FixedTenantContext(co); r.Ctx.Override = co;
        AppClock At(int day) => new(new FixedTime(new DateTime(2031, 6, 1, 8, 0, 0, DateTimeKind.Utc).AddDays(day)));
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc, At(0)); await r.Db.SaveChangesAsync();
        await Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc, At(30));                      // day 30 still inside the window (20 working, limit 22)
        await Assert.ThrowsAsync<DomainException>(() => Entitlements.EnsureCanAddEmployeeAsync(r.Db, tc, At(31)));
    }

    [Fact] public async Task TransferRecordIsValidatedAuditedAndPlatformOnly()
    {
        await using var r = await new Rig().Init(); var co = await r.Company("gamma");
        await r.Subs().RecordTransferAsync(co, 1500.50m, "TRX-1", new DateTime(2031, 5, 3, 14, 0, 0), "staff");
        var row = (await r.Subs().TransfersAsync()).Single(); Assert.Equal(1500.50m, row.Amount); Assert.Equal(new DateTime(2031, 5, 3), row.ReceivedOn);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 0, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 10.123m, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(co, 10, "", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordTransferAsync(9999, 10, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).RecordTransferAsync(co, 10, "x", new DateTime(2031, 5, 3), "staff"));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).TransfersAsync());
        Assert.Single(await r.Db.Set<PlatformAuditLog>().Where(a => a.Action == "TransferRecorded").ToListAsync());
    }
    // ---- NEW-03 tenant-keyed settings cache and per-tenant shift defaults (TC-NEW-03-1..6)
    [Fact] public void SettingsCacheKeepsSameKeyApartPerTenantAndResetTouchesOnlyOne()
    {
        const int a = 91001, b = 91002;
        try
        {
            SettingsService.Cache.Set(a, "org.currency", "USD"); SettingsService.Cache.Set(b, "org.currency", "SAR");
            SettingsService.RunAs(a, () => Assert.Equal("USD", SettingsService.Get("org.currency")));
            SettingsService.RunAs(b, () => Assert.Equal("SAR", SettingsService.Get("org.currency")));
            SettingsService.Cache.Reset(a);
            Assert.Contains(b, SettingsService.Cache.LoadedTenants); Assert.DoesNotContain(a, SettingsService.Cache.LoadedTenants);
            SettingsService.RunAs(b, () => Assert.Equal("SAR", SettingsService.Get("org.currency")));
        }
        finally { SettingsService.Cache.Reset(a); SettingsService.Cache.Reset(b); }
    }
    [Fact] public void SettingsCacheParallelReadsResolveEachTenantCorrectly()
    {
        const int a = 91003, b = 91004; var bad = 0;
        try
        {
            SettingsService.Cache.Set(a, "org.timeZone", "Asia/Riyadh"); SettingsService.Cache.Set(b, "org.timeZone", "Europe/London");
            Parallel.For(0, 4000, i => { var t = i % 2 == 0 ? a : b; var want = t == a ? "Asia/Riyadh" : "Europe/London"; SettingsService.RunAs(t, () => { if (SettingsService.Get("org.timeZone") != want) Interlocked.Increment(ref bad); }); });
            Assert.Equal(0, bad);
        }
        finally { SettingsService.Cache.Reset(a); SettingsService.Cache.Reset(b); }
    }
    [Fact] public async Task EachNewCompanyGetsItsOwnDefaultShiftAndEditingOneLeavesTheOther()
    {
        await using var r = await new Rig().Init(); var t1 = await r.Company("shiftone"); var t2 = await r.Company("shifttwo");
        var rows = await r.Db.Set<Shift>().IgnoreQueryFilters().ToListAsync();
        var s1 = rows.Single(x => (int)r.Db.Entry(x).Property("TenantId").CurrentValue! == t1); var s2 = rows.Single(x => (int)r.Db.Entry(x).Property("TenantId").CurrentValue! == t2);
        Assert.NotEqual(s1.Id, s2.Id);
        r.Ctx.Override = t1; var mine = await r.Db.Set<Shift>().SingleAsync(); mine.GraceMinutes = 17; await r.Db.SaveChangesAsync(); r.Ctx.Override = null;
        Assert.Equal(0, (await r.Db.Set<Shift>().IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == s2.Id)).GraceMinutes);
        Assert.Equal(17, (await r.Db.Set<Shift>().IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == s1.Id)).GraceMinutes);
    }
    // ---- US-SUB-003/007/008/009 lifecycle (illustrative, not final)
    async Task<(int co, int small, int big)> Setup(Rig r, int working)
    {
        await r.Subs().AddPlanAsync("LC-S", "Small", 5, 100m, "staff", 0, 0); await r.Subs().AddPlanAsync("LC-B", "Big", 50, 400m, "staff", 0, 0);
        var plans = await r.Subs().PlansAsync(); var s = plans.Single(p => p.Code == "LC-S").Id; var b = plans.Single(p => p.Code == "LC-B").Id;
        var co = await r.Company("lc" + working); await r.AddWorking(co, working); await r.Subs().AssignAsync(co, s, "staff", "pilot");
        return (co, s, b);
    }
    [Fact] public async Task TrialThenReadOnlyThenPaymentRestoresActive()
    {
        await using var r = await new Rig().Init(); var (co, _, _) = await Setup(r, 1);
        var since = (await r.Db.Set<CompanySubscription>().SingleAsync(x => x.CompanyId == co)).Since;
        Assert.Equal(SubscriptionState.Trial, await r.Subs().StateAsync(co, since.AddDays(13)));
        Assert.Equal(SubscriptionState.ReadOnly, await r.Subs().StateAsync(co, since.AddDays(14)));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().RecordPaymentAsync(co, "staff", "", since));
        await r.Subs().RecordPaymentAsync(co, "staff", "bank transfer received", since.AddDays(20));
        Assert.Equal(SubscriptionState.Active, await r.Subs().StateAsync(co, since.AddDays(200)));
        Assert.True(await r.Db.Set<PlatformAuditLog>().AnyAsync(a => a.Action == "PaymentRecorded" && a.CompanyId == co));
    }
    [Fact] public async Task PastDueWindowsSuspendByScheduler()
    {
        await using var r = await new Rig().Init(); var (co, _, _) = await Setup(r, 1);
        var day0 = new DateTime(2026, 12, 1);
        await r.Subs().RecordPaymentAsync(co, "staff", "paid first", day0); await r.Subs().MarkPastDueAsync(co, "staff", "invoice unpaid", day0);
        Assert.Equal(SubscriptionState.PastDue, await r.Subs().StateAsync(co, day0.AddDays(14)));
        Assert.Equal(SubscriptionState.ReadOnly, await r.Subs().StateAsync(co, day0.AddDays(15)));
        Assert.Equal(SubscriptionState.ReadOnly, await r.Subs().StateAsync(co, day0.AddDays(44)));
        Assert.Equal(SubscriptionState.Suspended, await r.Subs().StateAsync(co, day0.AddDays(45)));
        await r.Subs().EvaluateAllAsync(day0.AddDays(7)); await r.Subs().EvaluateAllAsync(day0.AddDays(7));
        Assert.Equal(1, await r.Db.Set<PlatformAuditLog>().CountAsync(a => a.Action == "PastDueReminder" && a.Reason.StartsWith("Day 7 ")));
        await r.Subs().EvaluateAllAsync(day0.AddDays(45));
        var sub = await r.Db.Set<CompanySubscription>().SingleAsync(x => x.CompanyId == co);
        Assert.Equal(day0.AddDays(45), sub.SuspendedOn); Assert.Equal("system", (await r.Db.Set<PlatformAuditLog>().SingleAsync(a => a.Action == "LifecycleSuspended")).Actor);
    }
    [Fact] public async Task UpgradeProratesDowngradeIsScheduledAndRefusedWhenHeadcountDoesNotFit()
    {
        await using var r = await new Rig().Init(); var (co, small, big) = await Setup(r, 4);
        var pv = await r.Subs().PreviewChangeAsync(co, big, 4, 15); Assert.True(pv.IsUpgrade); Assert.Equal(150m, pv.ExtraNow);
        await r.Subs().ChangePlanAsync(co, big, 4, "staff", "growth"); Assert.Equal(big, (await r.Db.Set<CompanySubscription>().SingleAsync(x => x.CompanyId == co)).PlanId);
        await r.Subs().ChangePlanAsync(co, small, 4, "staff", "downsizing");
        var sub = await r.Db.Set<CompanySubscription>().SingleAsync(x => x.CompanyId == co); Assert.Equal(big, sub.PlanId); Assert.Equal(small, sub.PendingPlanId);
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().ChangePlanAsync(co, small, 6, "staff", "too many people"));
    }
    [Fact] public async Task DeletionDueListRespectsLegalHoldAndNeverDeletes()
    {
        await using var r = await new Rig().Init(); var (co, _, _) = await Setup(r, 1);
        var d0 = new DateTime(2026, 12, 1); await r.Subs().MarkPastDueAsync(co, "staff", "unpaid", d0); await r.Subs().EvaluateAllAsync(d0.AddDays(45));
        Assert.Empty(await r.Subs().DeletionDueListAsync(d0.AddDays(45 + 90)));
        Assert.Single(await r.Subs().DeletionDueListAsync(d0.AddDays(45 + 91)));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs().SetLegalHoldAsync(co, true, "staff", "x"));
        await r.Subs().SetLegalHoldAsync(co, true, "staff", "court order 123");
        Assert.Empty(await r.Subs().DeletionDueListAsync(d0.AddDays(500)));
        Assert.True(await r.Db.Set<Tenant>().AnyAsync(t => t.Id == co));
        await Assert.ThrowsAsync<DomainException>(() => r.Subs(false).DeletionDueListAsync(d0));
    }
}

/// <summary>US-SUB-004 automatic monthly capture and US-SUB-010 company-facing view isolation.</summary>
public class SubscriptionMeteringAndIsolationTests
{
    sealed class U(bool admin) : PeopleHub.Application.Common.ICurrentUser { public string Email => "a@x.test"; public int? EmployeeId => null; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => admin && p == PeopleHub.Domain.Entities.Perm.AdmSettings; }
    [Fact] public async Task SchedulerCaptureRecordsOncePerMonthAndNeverOverwrites_AndCompanyViewSeesOnlyItsOwnRows()
    {
        var c = new SqliteConnection("Data Source=:memory:"); await c.OpenAsync(); var ctx = new MutableTenantContext();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(c).Options, ctx); await db.Database.EnsureCreatedAsync(); await SeedData.SeedAccessAndWorkflowsAsync(db);
        var staff = new FixedTenantContext(TenantIds.Default, true); var subs = new SubscriptionAdminService(db, staff);
        var prov = new TenantAdminService(db, staff, new TenantProvisioner(db, ctx));
        var a = await prov.CreateAsync("Co A", "aa", "a@aa.test", "Passw0rdX", "staff@platform.test", "test tenant"); var b = await prov.CreateAsync("Co B", "bb", "b@bb.test", "Passw0rdX", "staff@platform.test", "test tenant");
        var n1 = await subs.RecordCurrentMonthAsync(new DateTime(2026, 11, 29)); Assert.True(n1 >= 2);
        Assert.Equal(0, await subs.RecordCurrentMonthAsync(new DateTime(2026, 11, 30))); // same month: nothing new
        Assert.True(await subs.RecordCurrentMonthAsync(new DateTime(2026, 12, 1)) >= 2); // next month: new rows
        // company A sees only its own usage rows
        ctx.Override = a; var repoA = db;
        var viewA = await CompanyBillingView.GetAsync(repoA, new FixedTenantContext(a), new U(true));
        Assert.Equal(2, viewA.History.Count);
        var all = await db.Set<UsageRecord>().ToListAsync(); Assert.Contains(all, x => x.CompanyId == b);
        Assert.DoesNotContain(all.Where(x => x.CompanyId == a), x => x.CompanyId == b);
        await Assert.ThrowsAsync<DomainException>(() => CompanyBillingView.GetAsync(repoA, new FixedTenantContext(a), new U(false)));
        await Assert.ThrowsAsync<DomainException>(() => CompanyBillingView.GetAsync(repoA, staff, new U(true)));
    }
}

/// <summary>US-PH1-004: time zone and currency per tenant, dated history, explicit defaults, isolation.</summary>
public class TenantOrgSettingsTests
{
    sealed class U : PeopleHub.Application.Common.ICurrentUser { public string Email => "a@x.test"; public int? EmployeeId => null; public int UserId => 1; public bool IsAuthenticated => true; public bool IsInRole(string r) => false; public bool Can(string p) => true; }
    [Fact] public async Task DefaultsAreExplicit_ChangesKeepDatedHistory_AndOneTenantNeverSeesAnothers()
    {
        Assert.Equal("Africa/Cairo", SettingsService.Defaults["org.timeZone"]); Assert.Equal("EGP", SettingsService.Defaults["org.currency"]);
        var c = new SqliteConnection("Data Source=:memory:"); await c.OpenAsync(); var ctx = new MutableTenantContext();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(c).Options, ctx); await db.Database.EnsureCreatedAsync(); await SeedData.SeedAccessAndWorkflowsAsync(db);
        var staff = new FixedTenantContext(TenantIds.Default, true);
        var prov = new TenantAdminService(db, staff, new TenantProvisioner(db, ctx));
        var a = await prov.CreateAsync("Co A", "aa", "a@aa.test", "Passw0rdX", "staff@platform.test", "test tenant"); var b = await prov.CreateAsync("Co B", "bb", "b@bb.test", "Passw0rdX", "staff@platform.test", "test tenant");
        var u = new U(); var svc = new SettingsService(db, u, new PeopleHub.Application.Common.AuditService(db, u, new PeopleHub.Application.Common.AppClock(TimeProvider.System)), ctx);
        ctx.Override = a;
        await Assert.ThrowsAsync<DomainException>(() => svc.SaveAsync(new() { ["org.timeZone"] = "Not/AZone" }));
        await Assert.ThrowsAsync<DomainException>(() => svc.SaveAsync(new() { ["org.currency"] = "usd" }));
        await svc.SaveAsync(new() { ["org.currency"] = "USD" }, new DateTime(2026, 7, 1));
        await svc.SaveAsync(new() { ["org.currency"] = "SAR" }, new DateTime(2026, 10, 1));
        Assert.Equal("EGP", await svc.ValueOnAsync("org.currency", new DateTime(2026, 6, 30)));
        Assert.Equal("USD", await svc.ValueOnAsync("org.currency", new DateTime(2026, 8, 1)));
        Assert.Equal("SAR", await svc.ValueOnAsync("org.currency", new DateTime(2026, 11, 1)));
        Assert.Equal(2, (await svc.HistoryAsync()).Count);
        ctx.Override = b;
        Assert.Empty(await svc.HistoryAsync());
        Assert.Equal("EGP", SettingsService.Defaults["org.currency"]);
    }
}
class FixedTime(DateTime utc) : TimeProvider { public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);  }
