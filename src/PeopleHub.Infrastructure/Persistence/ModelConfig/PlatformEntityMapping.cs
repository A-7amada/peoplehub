using Microsoft.EntityFrameworkCore;
using PeopleHub.Domain.Entities;
using PeopleHub.Application.Common.Tenancy;

namespace PeopleHub.Infrastructure.Persistence.ModelConfig;

/// <summary>Platform tables (tenants, plans, subscriptions, billing) and decimal precision. Called from AppDbContext.OnModelCreating; ModelSnapshotTests proves the model is unchanged.</summary>
static class PlatformEntityMapping
{
    public static void Apply(ModelBuilder b)
    {
        b.Entity<Tenant>().HasData(new Tenant { Id = TenantIds.Default, Name = "Demo company", Slug = "demo" });
        b.Entity<Tenant>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<PlatformUser>().HasIndex(x => x.Email).IsUnique();
        b.Entity<PlatformAuditLog>().HasIndex(x => x.At);
        b.Entity<Plan>().HasIndex(x => x.Code).IsUnique(); b.Entity<Plan>().Property(x => x.MonthlyPrice).HasPrecision(18, 2);
        b.Entity<CompanySubscription>().HasIndex(x => x.CompanyId).IsUnique();
        b.Entity<BankTransferRecord>().Property(x => x.Amount).HasPrecision(18, 2); b.Entity<BankTransferRecord>().HasIndex(x => new { x.CompanyId, x.ReceivedOn });
        b.Entity<UsageRecord>().HasIndex(x => new { x.CompanyId, x.Year, x.Month }).IsUnique();
        // Leave quantities keep four decimals so an hourly request (hours / hours-per-day) is stored exactly (ADR-0022 unit 3b).
        b.Entity<LeaveBalance>().Property(x => x.Entitled).HasPrecision(18, 4); b.Entity<LeaveBalance>().Property(x => x.CarriedOver).HasPrecision(18, 4); b.Entity<LeaveBalance>().Property(x => x.Used).HasPrecision(18, 4);
        b.Entity<LeaveRequest>().Property(x => x.Days).HasPrecision(18, 4); b.Entity<LeaveRequest>().Property(x => x.Hours).HasPrecision(18, 4); b.Entity<LeaveTransaction>().Property(x => x.Delta).HasPrecision(18, 4);
    }
}
