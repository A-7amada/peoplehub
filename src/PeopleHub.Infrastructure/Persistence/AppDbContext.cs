using Microsoft.EntityFrameworkCore;
using PeopleHub.Domain.Entities;
using PeopleHub.Domain.Interfaces;
using PeopleHub.Application.Common.Tenancy;
using PeopleHub.Application.Common.Events;

namespace PeopleHub.Infrastructure.Persistence;

/// <summary>EF Core implementation of the repository port. Navigations are auto-included.</summary>
public class AppDbContext : DbContext, IRepository
{
    readonly ITenantContext? tenant;
    readonly IDomainEventDispatcher? events;
    public AppDbContext(DbContextOptions options, ITenantContext? tenant = null, IDomainEventDispatcher? events = null) : base(options) { this.tenant = tenant; this.events = events; }
    /// <summary>Read by the global query filter on every query (Ambient Context, ADR-0003). No context means the default tenant.</summary>
    protected int CurrentTenantId => tenant?.TenantId ?? TenantIds.Default;
    /// <summary>The company this context works for right now (read by the PostgreSQL tenant-session interceptor).</summary>
    public int EffectiveTenantId => CurrentTenantId;
    /// <summary>True for platform staff and platform jobs, which may see every company (explicit bypass under row-level security).</summary>
    public bool IsPlatformScope => tenant?.IsPlatform ?? false;
    static readonly string[] NotTenantOwned = [nameof(Tenant), nameof(ScheduledJobState), nameof(PlatformUser), nameof(PlatformAuditLog), nameof(Plan), nameof(CompanySubscription), nameof(UsageRecord), nameof(BankTransferRecord)];
    void ApplyTenantFilter<T>(ModelBuilder b) where T : class =>
        b.Entity<T>().HasQueryFilter(e => EF.Property<int>(e, "TenantId") == CurrentTenantId);

    public IQueryable<T> Query<T>() where T : class => Set<T>();
    public void Add<T>(T entity) where T : class => Set<T>().Add(entity);
    public void AddRange<T>(IEnumerable<T> entities) where T : class => Set<T>().AddRange(entities);
    public void Remove<T>(T entity) where T : class => Set<T>().Remove(entity);
    public Task<List<T>> ToListAsync<T>(IQueryable<T> q) => EntityFrameworkQueryableExtensions.ToListAsync(q);
    public Task<T?> FirstOrDefaultAsync<T>(IQueryable<T> q) => EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(q);
    public Task<bool> AnyAsync<T>(IQueryable<T> q) => EntityFrameworkQueryableExtensions.AnyAsync(q);
    public Task<int> CountAsync<T>(IQueryable<T> q) => EntityFrameworkQueryableExtensions.CountAsync(q);
    public Task SaveAsync() => SaveChangesAsync();

    public async Task AtomicAsync(Func<Task> work)
    {
        if (Database.CurrentTransaction != null) { await work(); return; }
        await using var tx = await Database.BeginTransactionAsync();
        try { await work(); await tx.CommitAsync(); }
        catch { await tx.RollbackAsync(); ChangeTracker.Clear(); throw; }
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var raised = CollectDomainEvents();
        // Captured pre-save, mapped to events post-save so an added employee's store id is known (US-D2-005).
        var touchedEmployees = ChangeTracker.Entries<Employee>().Where(x => x.State is EntityState.Added or EntityState.Modified).Select(x => x.Entity).ToList();
        var finalizedRuns = ChangeTracker.Entries<PayrollRun>()
            .Where(x => x.State == EntityState.Modified && x.Property(p => p.Status).IsModified && Equals(x.Property(p => p.Status).CurrentValue, PayrollStatus.Finalized))
            .Select(x => (x.Entity.Id, x.Entity.CalculationVersion)).ToList();
        var n = await SaveGuardedAsync(ct);
        if (events != null)
        {
            foreach (var emp in touchedEmployees) raised.Add(new EmployeeLedgerUpserted(CurrentTenantId, emp.Id));
            foreach (var (id, ver) in finalizedRuns) raised.Add(new PayrollFinalized(CurrentTenantId, id, ver));
            if (raised.Count > 0) await events.DispatchAsync(raised, ct);
        }
        return n;
    }

    /// <summary>Events are derived from tracked state changes before the save and published only after it succeeded.</summary>
    List<IDomainEvent> CollectDomainEvents()
    {
        var list = new List<IDomainEvent>();
        foreach (var e in ChangeTracker.Entries<Employee>().Where(x => x.State == EntityState.Modified))
        {
            var p = e.Property(x => x.Status);
            if (p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)) list.Add(new EmployeeStatusChanged(CurrentTenantId, e.Entity.Id, p.OriginalValue, p.CurrentValue));
        }
        return list;
    }

    /// <summary>Synchronous saves would skip the tenant stamp, the cross-tenant guards, the append-only rules and domain events,
    /// so they are refused. Use SaveChangesAsync (ADR-0002, ADR-0023).</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new InvalidOperationException("Synchronous SaveChanges is not allowed: it bypasses the tenant guards. Use SaveChangesAsync.");

    static readonly System.Reflection.MethodInfo CheckRefs = typeof(AppDbContext).GetMethod(nameof(CheckReferencesAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    Dictionary<string, Type>? tenantTypes;

    /// <summary>The database has no foreign keys, so a row can carry an EmployeeId (or DepartmentId, ShiftId ...) that belongs to another
    /// company. For every int property named after a tenant-owned entity (EmployeeId -> Employee), refuse the write when the target
    /// exists in another tenant but not in this one. Ids that exist nowhere keep their current behaviour (ADR-0023).</summary>
    async Task GuardReferencesAsync(CancellationToken ct)
    {
        tenantTypes ??= Model.GetEntityTypes().Where(t => t.FindProperty("TenantId") != null && t.FindProperty("Id")?.ClrType == typeof(int) && !t.IsOwned())
            .GroupBy(t => t.ClrType.Name).ToDictionary(g => g.Key, g => g.First().ClrType, StringComparer.OrdinalIgnoreCase);
        var wanted = new Dictionary<Type, HashSet<int>>();
        foreach (var e in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified && e.Metadata.FindProperty("TenantId") != null))
            foreach (var p in e.Properties)
            {
                var n = p.Metadata.Name;
                if (n.Length < 3 || !n.EndsWith("Id") || n is "TenantId" or "Id" || (p.Metadata.ClrType != typeof(int) && p.Metadata.ClrType != typeof(int?))) continue;
                if (e.State == EntityState.Modified && !p.IsModified) continue;
                if (!tenantTypes.TryGetValue(n == "ManagerId" ? "Employee" : n[..^2], out var target) || p.CurrentValue is not int v || v <= 0) continue;
                if (!wanted.TryGetValue(target, out var set)) wanted[target] = set = [];
                set.Add(v);
            }
        foreach (var (type, ids) in wanted)
            await (Task)CheckRefs.MakeGenericMethod(type).Invoke(this, [ids, ct])!;
    }
    async Task CheckReferencesAsync<T>(HashSet<int> ids, CancellationToken ct) where T : class
    {
        var list = ids.ToList();
        var here = await Set<T>().Where(x => list.Contains(EF.Property<int>(x, "Id"))).Select(x => EF.Property<int>(x, "Id")).ToListAsync(ct);
        var missing = list.Except(here).ToList(); if (missing.Count == 0) return;
        var tenantId = CurrentTenantId;
        if (await Set<T>().IgnoreQueryFilters().AnyAsync(x => missing.Contains(EF.Property<int>(x, "Id")) && EF.Property<int>(x, "TenantId") != tenantId, ct))
            throw new InvalidOperationException($"Cross-tenant reference refused ({typeof(T).Name}).");
    }

    async Task<int> SaveGuardedAsync(CancellationToken ct)
    {
        if (ChangeTracker.Entries().Any(e => (e.Entity is EmployeeGrievanceAppeal or EmployeeGrievanceAppealDecision or EmployeeGrievanceResponse or EmployeeCaseFile or EmployeeCaseAccess or ApprovalVote or PayrollCalculationSnapshot or LeaveTransaction or AuditLog or DevicePunch or AttendanceEvidence or AttendancePeriodLock or AssetMovement or PerformanceResponse or WorkflowRevision or PipProgress or ApprovalAssignment or ApprovalAction or TrainingCertificate or TrainingOutcome or RecruitmentEvent or CandidateOffer or CandidateOfferEvent or TrainingCertificateAlert or CompetencyApplication or BenefitPlan or BenefitEnrollment or BenefitCancellation or EmployeeCaseEvent or PayrollBankResult or ApprovalReminder or SalaryStructure or SalaryStructureApplication or SalaryStructurePublication or PayrollAdjustment or PayrollAdjustmentEvent) && e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Append-only business evidence cannot be edited or deleted.");
        if(ChangeTracker.Entries<EmployeeCase>().Any(e=>e.State==EntityState.Deleted||e.State==EntityState.Modified&&e.Properties.Any(p=>p.IsModified&&p.Metadata.Name is not("ChangeStamp" or "Revision"))))throw new InvalidOperationException("Case source records cannot be edited or deleted.");
        if(ChangeTracker.Entries<EmployeeGrievance>().Any(e=>e.State==EntityState.Deleted||e.State==EntityState.Modified&&e.Properties.Any(p=>p.IsModified&&p.Metadata.Name is not("ChangeStamp" or "Revision"))))throw new InvalidOperationException("Grievance source records cannot be edited or deleted.");
        StampAndGuardTenant();
        await GuardReferencesAsync(ct);
        foreach (var e in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified))
            e.Property("Revision").CurrentValue = Guid.NewGuid().ToString("N");
        return await base.SaveChangesAsync(ct);
    }

    /// <summary>Tenant stamping (ADR-0002): new rows take the current tenant; an existing row can never change tenant
    /// or be written from another tenant's context.</summary>
    void StampAndGuardTenant()
    {
        foreach (var e in ChangeTracker.Entries().Where(e => e.Metadata.FindProperty("TenantId") != null))
        {
            var p = e.Property("TenantId");
            if (e.State == EntityState.Added) p.CurrentValue = CurrentTenantId;
            else if (e.State is EntityState.Modified or EntityState.Deleted)
            {
                if (e.State == EntityState.Modified && p.IsModified) throw new InvalidOperationException("TenantId cannot be changed.");
                if ((int)p.CurrentValue! != CurrentTenantId) throw new InvalidOperationException("Cross-tenant write refused.");
            }
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        ConfigureDecimalStorage(c); // Strategy: each provider decides how decimals are stored (ADR-0015).
        c.Properties<TimeSpan>().HaveConversion<long>();
    }

    /// <summary>Strategy hook. SQLite has no native decimal, so the local/test provider stores REAL.
    /// PgDbContext overrides this with exact numeric(18,2).</summary>
    protected virtual void ConfigureDecimalStorage(ModelConfigurationBuilder c)
    {
        c.Properties<decimal>().HaveConversion<double>();
        c.Properties<decimal?>().HaveConversion<double>();
    }

    /// <summary>Cipher for sensitive columns (ADR-0021). Tests override it with their own key.</summary>
    protected virtual PeopleHub.Infrastructure.Security.FieldCipher Cipher => PeopleHub.Infrastructure.Security.FieldCipher.Default;

    /// <summary>The one list of encrypted columns. Encrypted columns cannot be filtered or sorted in SQL.</summary>
    void ApplyFieldEncryption(ModelBuilder b)
    {
        var cipher = Cipher;
        void Encrypt<T>(System.Linq.Expressions.Expression<Func<T, string?>> property, string column) where T : class =>
            b.Entity<T>().Property(property).HasConversion(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<string?, string?>(v => cipher.Encrypt(v, column), v => cipher.Decrypt(v, column)));
        Encrypt<AppUser>(x => x.TotpSecret, "AppUser.TotpSecret");
        Encrypt<PlatformUser>(x => x.TotpSecret, "PlatformUser.TotpSecret");
        Encrypt<Employee>(x => x.NationalId, "Employee.NationalId");
        Encrypt<Employee>(x => x.Iban, "Employee.Iban");
        Encrypt<PayrollLine>(x => x.IbanSnapshot, "PayrollLine.IbanSnapshot");
        Encrypt<LedgerHubConnection>(x => x.ApiKey, "LedgerHubConnection.ApiKey");
        Encrypt<LedgerHubConnection>(x => x.SigningSecret, "LedgerHubConnection.SigningSecret");
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        ApplyFieldEncryption(b);
        ModelConfig.HrEntityMapping.Apply(b);
        ModelConfig.PlatformEntityMapping.Apply(b);
        // Shared database, TenantId on every customer table with a global query filter (ADR-0001, ADR-0002).
        foreach (var entity in b.Model.GetEntityTypes().Where(t => t.BaseType == null && !t.IsOwned() && !NotTenantOwned.Contains(t.ClrType.Name)).ToList())
        {
            b.Entity(entity.ClrType).Property<int>("TenantId").HasDefaultValue(TenantIds.Default);
            b.Entity(entity.ClrType).HasIndex("TenantId");
            typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(entity.ClrType).Invoke(this, [b]);
        }
        ModelConfig.TenantUniqueKeys.Apply(b);
        foreach (var entity in b.Model.GetEntityTypes())
            b.Entity(entity.ClrType).Property<string>("Revision").HasDefaultValue("").IsConcurrencyToken();
        if (Database.IsNpgsql())
            foreach (var prop in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()).Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)))
            {
                prop.SetColumnType("timestamp without time zone");
                prop.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(v => DateTime.SpecifyKind(v, DateTimeKind.Unspecified), v => DateTime.SpecifyKind(v, DateTimeKind.Unspecified)));
            }
    }
}
