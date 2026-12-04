using Microsoft.EntityFrameworkCore;
using PeopleHub.Domain.Entities;
using PeopleHub.Application.Common.Tenancy;

namespace PeopleHub.Infrastructure.Persistence.ModelConfig;

/// <summary>Indexes, foreign keys, auto-includes and entity registration for the HR, approvals, payroll, performance and recruitment tables. Called from AppDbContext.OnModelCreating; ModelSnapshotTests proves the model is unchanged.</summary>
static class HrEntityMapping
{
    public static void Apply(ModelBuilder b)
    {
        b.Entity<ApprovalVote>().HasIndex(x=>new{x.Kind,x.RequestId,x.StageIndex,x.ParticipantEmployeeId}).IsUnique();
        b.Entity<ApprovalVote>().HasIndex(x=>new{x.Kind,x.RequestId,x.StageIndex,x.ActorEmployeeId}).IsUnique();
        b.Entity<PayrollAdjustment>().HasIndex(x=>x.TargetRunId);b.Entity<PayrollAdjustmentEvent>().HasIndex(x=>new{x.AdjustmentId,x.Sequence}).IsUnique();
        b.Entity<SalaryStructure>();b.Entity<SalaryStructurePublication>();b.Entity<IntegrationEntry>();b.Entity<LegalHold>();b.Entity<LeaveEncashment>();b.Entity<WorkflowDraft>();b.Entity<CandidateFile>();b.Entity<Skill>();b.Entity<EmployeeSkill>();b.Entity<SkillRequirement>();b.Entity<SkillCourseLink>();b.Entity<SalaryStructureApplication>().HasIndex(x=>x.EmployeeId);
        b.Entity<ApprovalReminder>().HasIndex(x=>new{x.Kind,x.RequestId,x.StageIndex,x.UserId,x.OnDate}).IsUnique();
        b.Entity<PayrollBankResult>().HasIndex(x=>new{x.LineId,x.Version}).IsUnique();
        b.Entity<EmployeeCaseFile>().HasIndex(x=>x.Token).IsUnique();
        b.Entity<IntegrationEvent>().HasIndex(x=>x.IdempotencyKey);b.Entity<IntegrationEvent>().HasIndex(x=>new{x.Status,x.NextAttemptAt});
        b.Entity<LedgerHubConnection>();b.Entity<LedgerAccountMapping>();b.Entity<LedgerPayrollPosting>();
        b.Entity<EmployeeGrievanceAppeal>().HasIndex(x=>x.ResponseId).IsUnique();
        b.Entity<EmployeeGrievanceAppealDecision>().HasIndex(x=>x.AppealId).IsUnique();
        b.Entity<EmployeeGrievance>().HasIndex(x=>x.EmployeeId);
        b.Entity<EmployeeGrievanceResponse>().HasIndex(x=>x.GrievanceId);
        b.Entity<EmployeeCaseAccess>().HasIndex(x=>new{x.CaseId,x.UserId});
        b.Entity<EmployeeCase>();b.Entity<EmployeeCaseEvent>().HasIndex(x=>x.CaseId);
        b.Entity<BenefitCancellation>().HasIndex(x=>x.EnrollmentId).IsUnique();b.Entity<BenefitEnrollment>().HasIndex(x=>new{x.EmployeeId,x.PlanId});b.Entity<BenefitPlan>();b.Entity<BenefitClaim>().HasIndex(x=>x.EnrollmentId);
        b.Entity<CompetencyApplication>().HasIndex(x=>x.AppraisalId).IsUnique();
        b.Entity<TrainingCourse>().Property(x=>x.ApprovalStatus).HasDefaultValue("Legacy");b.Entity<JobOpening>().Property(x=>x.ApprovalStatus).HasDefaultValue("Legacy");
        b.Entity<CandidateOffer>().HasIndex(x=>x.CandidateId);b.Entity<CandidateOfferEvent>().HasIndex(x=>x.OfferId);
        b.Entity<CandidateInterview>().HasIndex(x=>new{x.CandidateId,x.StartsAt});b.Entity<RecruitmentEvent>().HasIndex(x=>x.CandidateId);
        b.Entity<TrainingCertificateAlert>().HasIndex(x=>new{x.CertificateId,x.OnDate}).IsUnique();
        b.Entity<TrainingCertificate>().HasIndex(x=>x.AttachmentToken).IsUnique();b.Entity<TrainingOutcome>().HasIndex(x=>x.EnrollmentId);
        b.Entity<ApprovalAssignment>().HasIndex(x=>new{x.Kind,x.RequestId,x.StageIndex});
        b.Entity<PipMilestone>().HasIndex(x=>x.AppraisalId);b.Entity<PipProgress>().HasIndex(x=>x.MilestoneId);
        b.Entity<WorkflowRevision>().HasIndex(x=>new{x.Kind,x.Hash});
        b.Entity<LoginSession>().HasIndex(x=>x.TokenHash).IsUnique();
        b.Entity<PerformanceResponse>().HasIndex(x=>new{x.AppraisalId,x.Kind});
        b.Entity<AssetMovement>().HasIndex(x=>x.AssetId);
        b.Entity<EmployeeShiftDay>().HasIndex(x=>new{x.EmployeeId,x.Date}).IsUnique();
        b.Entity<EmployeeDocument>().HasIndex(x=>x.AttachmentToken).IsUnique();
        b.Entity<EmployeeDependent>();b.Entity<LifecycleTask>();b.Entity<EmployeeProbation>().HasIndex(x=>x.EmployeeId).IsUnique();b.Entity<HrFieldDefinition>().HasIndex(x=>x.Label);b.Entity<EmployeeFieldValue>().HasIndex(x=>new{x.EmployeeId,x.FieldId}).IsUnique();
        b.Entity<AttendancePeriodLock>().HasIndex(x=>new{x.EmployeeId,x.Year,x.Month}).IsUnique();
        b.Entity<EmploymentChange>().HasIndex(x=>new{x.EmployeeId,x.EffectiveOn,x.Kind}).IsUnique();
        b.Entity<AttendanceEvidence>().HasIndex(x=>new{x.EmployeeId,x.Date});
        b.Entity<DevicePunch>().HasIndex(x=>x.IdempotencyKey);
        b.Entity<PayrollCalculationSnapshot>().HasIndex(x => new { x.RunId, x.Version }).IsUnique();
        b.Entity<LeaveTransaction>();
        b.Entity<EmployeeAssignment>();
        b.Entity<AppUser>().HasIndex(x => x.Email);
        b.Entity<Employee>(e =>
        {
            
            e.HasOne(x => x.JobTitle).WithMany().HasForeignKey(x => x.JobTitleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.Navigation(x => x.JobTitle).AutoInclude();
            e.Navigation(x => x.Department).AutoInclude();
            e.Navigation(x => x.Branch).AutoInclude();
        });
        // Approvable is an unmapped base: each request type gets its own table.
        b.Entity<LeaveRequest>(e => { e.Navigation(x => x.Employee).AutoInclude(); e.Navigation(x => x.LeaveType).AutoInclude(); });
        b.Entity<OvertimeRequest>().Navigation(x => x.Employee).AutoInclude();
        b.Entity<MissionRequest>(e => { e.Navigation(x => x.Employee).AutoInclude(); e.HasIndex(x => new { x.EmployeeId, x.StartDate }); e.Property(x => x.Days).HasPrecision(18, 4); });
        b.Entity<RemoteWorkRequest>(e => { e.Navigation(x => x.Employee).AutoInclude(); e.HasIndex(x => new { x.EmployeeId, x.StartDate }); e.Navigation(x => x.ExpandedDays).AutoInclude(); });
        b.Entity<RemoteWorkDay>(e => { e.HasIndex(x => new { x.RequestId, x.Date }); e.HasIndex(x => x.Date); });
        b.Entity<RemoteWorkEligibility>(e => { e.Navigation(x => x.Employee).AutoInclude(); e.HasIndex(x => x.EmployeeId); });
        b.Entity<RemoteGpsConsent>(e => { e.HasIndex(x => x.EmployeeId); });
        b.Entity<AttendanceCorrection>().Navigation(x => x.Employee).AutoInclude();
        b.Entity<AdvanceRequest>().Navigation(x => x.Employee).AutoInclude();
        b.Entity<AttendanceRecord>().HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
        b.Entity<AttendanceRecord>().Navigation(x => x.Employee).AutoInclude();
        b.Entity<LeaveBalance>().Navigation(x => x.LeaveType).AutoInclude();
        b.Entity<EmployeeSalaryComponent>().Navigation(x => x.Component).AutoInclude();
        b.Entity<PayrollLine>().Navigation(x => x.Employee).AutoInclude();
        
        b.Entity<Branch>(); b.Entity<Department>(); b.Entity<JobTitle>(); b.Entity<Shift>(); b.Entity<Holiday>(); b.Entity<LeaveType>();
        b.Entity<SalaryComponent>(); b.Entity<Contract>(); b.Entity<StatusHistory>(); b.Entity<CareerEvent>();
        b.Entity<ApprovalAction>();  b.Entity<RolePermission>(); b.Entity<Delegation>(); b.Entity<AppSetting>().HasIndex(x => x.Key); b.Entity<ProfileChangeRequest>().HasIndex(x => new { x.EmployeeId, x.Status }); b.Entity<SettingChange>().HasIndex(x => new { x.Key, x.EffectiveFrom }); b.Entity<DevicePunch>().HasIndex(x => new { x.DeviceUserId, x.Time }); b.Entity<EmailOutbox>(); b.Entity<PasswordReset>(); b.Entity<JobOpening>().Navigation(x => x.Department).AutoInclude(); b.Entity<Candidate>().Navigation(x => x.Job).AutoInclude(); b.Entity<PerformanceReview>().Navigation(x => x.Employee).AutoInclude(); b.Entity<TrainingCourse>(); b.Entity<PerfCycle>(); b.Entity<Feedback360>().HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerEmployeeId).OnDelete(DeleteBehavior.Restrict); b.Entity<Feedback360>().Navigation(x => x.Reviewer).AutoInclude(); b.Entity<CompetencyTemplate>(); b.Entity<CompetencyItem>(); b.Entity<PerfReminder>(); b.Entity<PerfBonus>(); b.Entity<PerfGoal>(); b.Entity<DevItem>(); b.Entity<PerfAppraisal>().Navigation(x => x.Employee).AutoInclude(); b.Entity<PerfAppraisal>().Navigation(x => x.Cycle).AutoInclude(); b.Entity<TrainingEnrollment>().Navigation(x => x.Course).AutoInclude(); b.Entity<TrainingEnrollment>().Navigation(x => x.Employee).AutoInclude(); b.Entity<Attachment>().HasIndex(x => x.Token).IsUnique();
        b.Entity<WorkflowDefinition>().Ignore(x => x.Steps); b.Entity<WorkflowStep>().Ignore(x => x.Token); b.Entity<Notification>(); b.Entity<AuditLog>();
        b.Ignore<Approvable>();
        b.Entity<PerfBonus>().HasIndex(x => x.AppraisalId).IsUnique();
        b.Entity<PerfAppraisal>().HasIndex(x => x.LegacyReviewId).IsUnique();
        b.Entity<Feedback360>().HasIndex(x => new { x.AppraisalId, x.ReviewerEmployeeId }).IsUnique();
        b.Entity<PayrollLine>().HasIndex(x => new { x.RunId, x.EmployeeId }).IsUnique();
        b.Entity<PayrollLine>().Property(x => x.AbsentDays).HasPrecision(18, 4);
        b.Entity<PayrollLine>().Property(x => x.MissionDays).HasPrecision(18, 4);
        b.Entity<PasswordReset>().HasIndex(x => x.Token).IsUnique();
        b.Entity<ScheduledJobState>().HasIndex(x => x.Name).IsUnique();
        
        b.Entity<StagedEmployeeRow>().HasIndex(x => new { x.BatchId, x.RowNumber }).IsUnique();
        b.Entity<StagedEmployeeRow>().HasOne<EmployeeImportBatch>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<CompanyAsset>(); b.Entity<Employee>(); b.Entity<PayrollRun>(); b.Entity<EmployeeImportBatch>(); b.Entity<Role>(); b.Entity<RehireRequest>(); b.Entity<TotpRecoveryCode>(); b.Entity<EmployeeLetter>(); b.Entity<LeavePolicy>(); b.Entity<LeaveEntitlementTier>(); // registered before tenant columns are added
    }
}
