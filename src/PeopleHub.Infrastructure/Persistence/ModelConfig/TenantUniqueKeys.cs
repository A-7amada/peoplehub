using Microsoft.EntityFrameworkCore;
using PeopleHub.Domain.Entities;
using PeopleHub.Application.Common.Tenancy;

namespace PeopleHub.Infrastructure.Persistence.ModelConfig;

/// <summary>Natural keys that are unique per tenant, not globally (ADR-0002). Called from AppDbContext.OnModelCreating; ModelSnapshotTests proves the model is unchanged.</summary>
static class TenantUniqueKeys
{
    public static void Apply(ModelBuilder b)
    {
        // Natural keys are unique per tenant, not globally (ADR-0002). Logins stay globally unique by email.
        b.Entity<CompanyAsset>().HasIndex("TenantId", nameof(CompanyAsset.Tag)).IsUnique();
        b.Entity<SalaryStructurePublication>().HasIndex("TenantId", nameof(SalaryStructurePublication.StructureId)).IsUnique();
        b.Entity<Skill>().HasIndex("TenantId", nameof(Skill.Name)).IsUnique();
        b.Entity<EmployeeSkill>().HasIndex("TenantId", nameof(EmployeeSkill.EmployeeId), nameof(EmployeeSkill.SkillId)).IsUnique();
        b.Entity<SkillCourseLink>().HasIndex("TenantId", nameof(SkillCourseLink.CourseId), nameof(SkillCourseLink.SkillId)).IsUnique(); b.Entity<SkillRequirement>().HasIndex("TenantId", nameof(SkillRequirement.SkillId), nameof(SkillRequirement.DepartmentId)).IsUnique();
        b.Entity<IntegrationEntry>().HasIndex("TenantId", nameof(IntegrationEntry.Name)).IsUnique();
        b.Entity<LegalHold>().HasIndex(nameof(LegalHold.EmployeeId));
        b.Entity<LeaveEncashment>().HasIndex(nameof(LeaveEncashment.EmployeeId)); b.Entity<LeaveEncashment>().Property(x => x.Days).HasPrecision(18, 4);
        b.Entity<WorkflowDraft>().HasIndex("TenantId", nameof(WorkflowDraft.Kind)).IsUnique();
        b.Entity<CandidateFile>().HasIndex("TenantId",nameof(CandidateFile.Token)).IsUnique();b.Entity<CandidateFile>().HasIndex(x=>x.CandidateId);
        b.Entity<Employee>().HasIndex("TenantId", nameof(Employee.Code)).IsUnique();
        b.Entity<Employee>().HasIndex("TenantId", nameof(Employee.Email)).IsUnique();
        b.Entity<PayrollRun>().HasIndex("TenantId", nameof(PayrollRun.Year), nameof(PayrollRun.Month)).IsUnique();
        b.Entity<EmployeeImportBatch>().HasIndex("TenantId", nameof(EmployeeImportBatch.FileHash)).IsUnique();
        b.Entity<TotpRecoveryCode>().HasIndex("TenantId", nameof(TotpRecoveryCode.UserId), nameof(TotpRecoveryCode.CodeHash));
        b.Entity<RehireRequest>().HasIndex("TenantId", nameof(RehireRequest.EmployeeId), nameof(RehireRequest.Status));
        b.Entity<EmployeeLetter>().HasIndex("TenantId", nameof(EmployeeLetter.EmployeeId), nameof(EmployeeLetter.Status));
        // ADR-0023 stage 1: values people or devices choose are unique per tenant, not across the whole database.
        b.Entity<IntegrationEvent>().HasIndex("TenantId", nameof(IntegrationEvent.IdempotencyKey)).IsUnique();
        b.Entity<LedgerHubConnection>().HasIndex("TenantId").IsUnique();
        b.Entity<LedgerAccountMapping>().HasIndex("TenantId", nameof(LedgerAccountMapping.Component)).IsUnique();
        b.Entity<LedgerPayrollPosting>().HasIndex("TenantId", nameof(LedgerPayrollPosting.RunId), nameof(LedgerPayrollPosting.CalcVersion)).IsUnique();
        b.Entity<WorkflowRevision>().HasIndex("TenantId", nameof(WorkflowRevision.Kind), nameof(WorkflowRevision.Hash)).IsUnique();
        b.Entity<HrFieldDefinition>().HasIndex("TenantId", nameof(HrFieldDefinition.Label)).IsUnique();
        b.Entity<DevicePunch>().HasIndex("TenantId", nameof(DevicePunch.IdempotencyKey)).IsUnique();
        b.Entity<AppSetting>().HasIndex("TenantId", nameof(AppSetting.Key)).IsUnique();
        b.Entity<AppUser>().HasIndex("TenantId", nameof(AppUser.Email)).IsUnique();
        b.Entity<LeavePolicy>().HasIndex("TenantId", nameof(LeavePolicy.LeaveTypeId)).IsUnique();
        b.Entity<LeaveEntitlementTier>().HasIndex("TenantId", nameof(LeaveEntitlementTier.LeaveTypeId));
        b.Entity<Role>().HasIndex("TenantId", nameof(Role.Code)).IsUnique();
    }
}
