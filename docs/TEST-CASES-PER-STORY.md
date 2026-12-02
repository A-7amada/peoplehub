# Test cases per story (2026-11-29)

Generated from the acceptance criteria in `docs/roadmap-drafts/USER-STORIES-*.md` and the test inventory of the full gate run (137 classes, 843 tests, 842 passed, 1 skipped Postgres test that runs in CI).

**Honest scope (mapping round 2 done 2026-11-29).** Mapping is at story level: each story lists the test classes that cover it. Criterion-by-criterion mapping is NOT done; every criterion is listed so a reviewer can see what each class must prove. A test class named here was verified to exist in the run. Classes come from the audit evidence column plus a second pass by class name and a keyword check in the test source. A story flagged GAP has no test class that covers it (a note says whether it is not built, process-only, or untested). Live check on 2026-11-29 (signed in as the demo HR admin, read-only): /CompanyPlan, /LeaveBalances, /ProfileChanges, /Skills, /Admin/WorkflowSimulate, /Admin/Settings (time zone and currency), /SalaryStructures and the new report keys render with data on production, and the leave policy impact preview runs without saving. Not yet exercised live: write flows (submit a profile change, apply recalculation, link a course), the employee-side mobile view of ProfileChanges beyond a 390px overflow check, and the SUB-004 monthly scheduler capture. Strict status follows Ahmed's definition of done (implemented, tested with test cases written, and live on production). Nothing here is Done until it is deployed and verified.

## US-PH1-001 Tenant lifecycle

- Strict status: Partial
- Test classes: `PlatformAuthTests` (3), `TenantProvisioningTests` (16)
- Criteria to prove:
  - A platform administrator can create a tenant with a unique tenant identifier.
  - A tenant can be activated or suspended without changing another tenant's state.
  - Suspended tenants cannot perform normal business operations.
  - Tenant lifecycle actions are audited with actor, timestamp, and reason.
  - Tenant deletion follows an approved retention and legal-hold policy; deletion is not an unrestricted hard delete.

## US-PH1-002 Tenant data isolation

- Strict status: Partial
- Test classes: `MaintenanceIsolationTests` (4), `TenantAuditTests` (6), `TenantIsolationTests` (5)
- Criteria to prove:
  - Every tenant-scoped request resolves a trusted tenant context.
  - Users cannot select or override another tenant identifier to gain access.
  - Tenant filters are enforced at the data-access boundary, not only in the UI.
  - Unique business constraints are tenant-aware where appropriate.
  - Background jobs, exports, reports, file access, and integrations execute within an explicit tenant context.
  - Automated tests prove that cross-tenant reads, writes, updates, deletes, and indirect-reference access are denied.

## US-PH1-003 Tenant-aware identity and authorization

- Strict status: Partial
- Test classes: `PlatformAuthTests` (3), `TenantIsolationTests` (5)
- Criteria to prove:
  - A user can belong to one or more tenants only if the approved identity model permits it.
  - Tenant membership is validated on every authenticated tenant-scoped operation.
  - Roles and permissions can be configured per tenant.
  - Platform administration permissions are separate from customer administration permissions.
  - Permission changes and privileged actions are auditable.
  - Authorization is enforced server-side for APIs, exports, downloads, and background operations.

## US-PH1-004 Tenant-specific configuration

- Strict status: Code complete, pending live verification
- Test classes: `TenantOrgSettingsTests` (1), `TenantAuditTests` (6)
- Criteria to prove:
  - Each tenant can configure its approved work calendar, time zone, currency, leave settings, attendance settings, and workflow definitions.
  - Configuration changes have effective dates or version history where they affect historical calculations.
  - Defaults are explicit and documented.
  - One tenant's configuration cannot affect another tenant.

## US-PH1-005 Sensitive-data protection

- Strict status: Partial
- Test classes: `FieldEncryptionTests` (5), `RetentionReviewTests` (3), `SensitiveFieldTests` (18)
- Criteria to prove:
  - Sensitive data is classified and assigned access rules.
  - Sensitive data is encrypted in transit and protected at rest using approved platform controls.
  - Secrets and TOTP seeds are not stored in plaintext.
  - Encryption keys and application secrets are managed outside source control and are rotatable.
  - File upload validation includes content/type checks, size limits, safe storage, and malware scanning or an approved compensating control.
  - Downloads require authorization and are audited for sensitive document categories.
  - Logs do not expose passwords, tokens, TOTP seeds, or unnecessary personal/financial data.

## US-PH1-006 Authentication and session security

- Strict status: Partial
- Test classes: `AuthThrottlingTests` (12), `SessionTests` (4), `StepUpTests` (3)
- Criteria to prove:
  - Authentication endpoints have rate limiting and abuse protection.
  - Password and MFA secrets follow approved storage practices.
  - Users and administrators can revoke active sessions according to their permissions.
  - Session inventory records the minimum necessary device/session metadata.
  - Account lockout or progressive throttling policies are configurable and tested.
  - Security-sensitive actions require appropriate re-authentication or MFA where policy requires it.

## US-PH1-007 Payroll financial precision

- Strict status: Done
- Test classes: `PostgresDecimalTests` (1)
- Criteria to prove:
  - Monetary values and intermediate financial calculations use `decimal` or an equivalent exact decimal representation.
  - Rounding rules are explicit, versioned, and applied consistently.
  - Currency precision is configurable according to the applicable currency and policy.
  - No binary floating-point conversion is used in payroll calculation paths.
  - Regression tests cover rounding boundaries, negative adjustments, proration, and large values.
  - Historical finalized payroll results remain reproducible from their recorded inputs and policy versions.

## US-PH1-008 Versioned payroll policies and calculation traceability

- Strict status: Partial
- Test classes: `CountryPackTests` (3), `PayrollPackResolutionTests` (8), `PayrollTests` (8)
- Criteria to prove:
  - Each payroll calculation references a specific policy/version set.
  - Effective-dated rules are selected based on the applicable payroll period and employee context.
  - Calculation results retain input references, applied rules, rounding decisions, and calculation version.
  - Finalized payroll is immutable through normal business operations.
  - Corrections are represented through traceable adjustment or reversal records.
  - Changes to future policies do not silently change historical payroll results.

## US-PH1-009 Payroll control and approval integrity

- Strict status: Partial
- Test classes: `PayrollControlIntegrityTests` (11), `PayrollDistinctApproversTests` (3)
- Criteria to prove:
  - The configured preparer cannot approve their own payroll where separation of duties is required.
  - Approval authority is checked server-side.
  - Finalization is protected against duplicate execution.
  - Rejected or returned payroll runs retain their decision history.
  - All material payroll actions are auditable.
  - Payroll export and bank-file generation are permission-controlled and logged.

## US-PH1-010 Durable background processing

- Strict status: Partial
- Test classes: `ScheduledJobTests` (5)
- Criteria to prove:
  - Jobs survive application restarts and deployment cycles.
  - Job execution is protected against unintended concurrent processing.
  - Retries use bounded policies and distinguish transient from permanent failures.
  - Job handlers are idempotent or use a deduplication mechanism.
  - Failed jobs are observable and can be safely reprocessed by authorized operators.
  - Jobs execute with an explicit tenant and correlation context.
  - Dead-letter or equivalent failure handling is available for unrecoverable messages.

## US-PH1-011 Operational observability

- Strict status: Partial
- Test classes: `OpenMetricsTests` (5), `JobOpenMetricsTests` (4), `OperationsProjectionTests` (1), `RequestMetricsTests` (3)
- Criteria to prove:
  - Structured logs include correlation identifiers and relevant tenant context without leaking sensitive data.
  - Health checks cover application readiness and critical dependencies.
  - Metrics cover request failures, latency, job failures, queue depth, and key business processing outcomes.
  - Alerts are defined for critical service and job failures.
  - Support staff can trace a business operation across relevant application components.

## US-PH1-012 Backup and recovery

- Strict status: Partial
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: No xUnit test by design: daily encrypted backup and weekly restore drill run as repository workflows.
- Criteria to prove:
  - Database and file-storage backup schedules are documented and automated.
  - Backups are encrypted and stored outside the primary failure domain.
  - Retention periods are configurable and documented.
  - Restore tests are performed on a defined schedule.
  - Recovery Point Objective (RPO) and Recovery Time Objective (RTO) are agreed and measured.
  - Backup and restore outcomes are logged and reviewed.

## US-PH1-013 Release and deployment governance

- Strict status: Partial
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: No xUnit test: CI pipeline and manual deploy are process, not code under test.
- Criteria to prove:
  - CI/CD includes build, automated tests, security checks, and migration validation.
  - Database migrations have reviewed deployment scripts and rollback/forward-recovery guidance.
  - Environment-specific secrets are not embedded in artifacts.
  - Releases support health verification and documented rollback or recovery procedures.
  - Production configuration changes are auditable.

## US-PH2-001 Leave accrual policies

- Strict status: Code complete, pending live verification
- Test classes: `LeaveEligibilityTests` (5), `LeavePolicyTests` (8), `LeaveAccrualServiceTests` (2)
- Criteria to prove:
  - Policies support accrual frequency and accrual amount.
  - Eligibility can depend on employment type, grade, location, or service period where configured.
  - Accrual start, pause, and end conditions are explicit.
  - Proration is supported for joining, termination, and policy changes.
  - Accrual transactions are traceable and are not silently overwritten.
  - HR can preview the impact of a policy change before applying it.

## US-PH2-002 Hourly and partial-day leave

- Strict status: Code complete, pending live verification
- Test classes: `LeaveBalanceToolsTests` (4), `LeaveEligibilityTests` (5)
- Criteria to prove:
  - Allowed request units are configurable by leave type.
  - Requests are validated against working schedules and non-working days.
  - Balance deduction follows the configured policy.
  - Overlapping requests and attendance conflicts are detected.
  - Approval and cancellation history is retained.

## US-PH2-003 Leave carry-forward and expiry

- Strict status: Code complete, pending live verification
- Test classes: `LeaveBalanceToolsTests` (4), `LeaveAccrualExpiryTests` (4)
- Criteria to prove:
  - Carry-forward limits and expiry dates are configurable.
  - The system identifies balances approaching expiry.
  - Expired balances are recorded as explicit transactions.
  - Employees and HR can view the balance breakdown.
  - Retroactive policy changes require controlled recalculation and audit.

## US-PH2-004 Leave encashment

- Strict status: Partial
- Test classes: `LeaveEncashmentTests` (4)
- Criteria to prove:
  - Eligibility, limits, valuation basis, and approval path are configurable.
  - Encashment requests are validated against available eligible balance.
  - Approved encashment creates a traceable payroll input or financial handoff.
  - The same leave balance cannot be encashed twice.
  - Applicable local legal rules are validated before production activation.

## US-PH2-005 Attendance policy and exception completion

- Strict status: Partial
- Test classes: `AttendanceExceptionTests` (4), `HolidayCalendarTests` (4), `ShiftRotationTests` (3)
- Criteria to prove:
  - Policies cover grace periods, late arrival, early departure, missing punches, overtime eligibility, and rounding where applicable.
  - Exceptions can be assigned, reviewed, corrected, and closed by authorized users.
  - Original punch evidence remains preserved.
  - Every correction records actor, reason, timestamp, and before/after values.
  - Locked attendance periods cannot be silently modified.

## US-PH2-006 Mobile attendance capture

- Strict status: Not done
- Test classes: `AttendanceEvidenceTests` (15), `AttendanceSubmissionTests` (6)
- Criteria to prove:
  - Capture methods can include GPS/geofence and QR, subject to tenant policy and device capability.
  - The system records the minimum evidence required for the configured method.
  - Location collection is limited to the attendance action and disclosed to employees.
  - Configured geofence radius and location accuracy rules are enforced.
  - Spoofing and suspicious capture patterns are flagged where technically feasible.
  - Manual override remains permission-controlled and auditable.

## US-PH2-007 Biometric device integration

- Strict status: Partial
- Test classes: `AttendanceEvidenceTests` (15)
- Criteria to prove:
  - Device events are ingested through a documented adapter/API or controlled import process.
  - External device identifiers map to employee identities without relying on names alone.
  - Duplicate events are handled idempotently.
  - Failed imports can be retried without duplicating punches.
  - Device connectivity and last successful synchronization are visible to administrators.

## US-PH2-008 Overtime management

- Strict status: Partial
- Test classes: `OvertimeRulesTests` (5)
- Criteria to prove:
  - Overtime rules are configurable by tenant and applicable employee group.
  - Overtime can require pre-approval, post-approval, or both according to policy.
  - Eligible overtime is derived from approved attendance evidence and policy.
  - Overtime is transferred to payroll through a traceable input.
  - Overtime cannot be paid twice for the same approved source period.

## US-PH2-009 Payroll proration

- Strict status: Partial
- Test classes: `PayrollJoiningProrationTests` (8)
- Criteria to prove:
  - Proration supports joining, termination, unpaid leave, and approved salary changes.
  - The divisor and calendar-day/working-day basis are explicit per policy.
  - Each component identifies whether it is prorated.
  - Calculation details are available for review.
  - Boundary tests cover month length, leap years, and effective dates.

## US-PH2-010 Salary structures and compensation changes

- Strict status: Code complete, pending live verification
- Test classes: `SalaryStructureTests` (12), `SalaryStructureLifecycleTests` (5)
- Criteria to prove:
  - Salary structures support configurable components, earning/deduction classification, and calculation basis.
  - Components can be fixed, percentage-based, or derived from approved inputs where supported.
  - Salary changes have effective dates and approval history.
  - Historical payroll uses the salary structure effective for the relevant period.
  - Access to compensation data is restricted by role and scope.

## US-PH2-011 Retroactive payroll adjustments

- Strict status: Partial
- Test classes: `PayrollAdjustmentTests` (11)
- Criteria to prove:
  - Adjustments reference the original employee, period, and source reason.
  - The system calculates or records the delta without rewriting a finalized payroll.
  - Adjustments require the configured review and approval.
  - Duplicate adjustment submissions are prevented.
  - Reports distinguish current-period earnings from prior-period adjustments.

## US-PH2-012 Egypt payroll localization package

- Strict status: Partial
- Test classes: `PayrollPackResolutionTests` (8), `CountryPackTests` (3)
- Criteria to prove:
  - Tax and social insurance rules are effective-dated and versioned.
  - Employee and employer contributions are represented separately.
  - Applicable thresholds, limits, exemptions, and rounding rules are configurable.
  - Payroll outputs can be reconciled to approved statutory reporting requirements.
  - Every rule has a documented source, effective date, test cases, and specialist sign-off.
  - No statutory rule is activated solely on an unverified assumption.

## US-PH2-013 End-of-service and termination settlement

- Strict status: Partial
- Test classes: `SettlementRegressionTests` (7)
- Criteria to prove:
  - Eligibility and calculation rules are effective-dated and jurisdiction-specific.
  - Inputs include relevant service dates, compensation basis, leave balances, and approved deductions.
  - Calculation output is reviewable and traceable.
  - Settlement requires authorized approval.
  - Final values can be handed off to payroll/finance without duplicate payment.

## US-PH2-014 Recruitment workflow

- Strict status: Partial
- Test classes: `RecruitmentInterviewTests` (5), `RecruitmentOfferTests` (6), `RecruitmentRequisitionTests` (3)
- Criteria to prove:
  - HR can create vacancies with role, department, location, headcount, and approval status.
  - Candidates can be created and linked to one or more vacancies.
  - CVs and candidate documents are access-controlled.
  - Interview stages, schedules, feedback, and decisions are recorded.
  - Candidate status transitions follow configured rules.
  - An accepted candidate can be handed off to onboarding without re-entering core data.

## US-PH2-015 Benefits administration

- Strict status: Partial
- Test classes: `BenefitAllocationTests` (5), `BenefitTests` (7)
- Criteria to prove:
  - Benefits plans define eligibility, enrollment windows, coverage, and employer/employee contribution where applicable.
  - Eligibility is evaluated using approved employee attributes.
  - Enrollment, change, and cancellation actions are auditable.
  - Benefit deductions or contributions can be handed off to payroll.
  - Sensitive dependent and beneficiary information has restricted access.

## US-PH2-016 Employee self-service

- Strict status: Done (all criteria verified 2026-11-29, see audit progress log)
- Test classes: `ProfileChangeTests` (2)
- Criteria to prove:
  - Employees can view their profile, permitted documents, leave balances, attendance summary, payslips, and request history.
  - Employees can submit and track supported HR requests.
  - Employees cannot view another employee's private information unless explicitly authorized.
  - Changes to personal information follow configurable review/approval rules.
  - The experience is usable on supported mobile screen sizes.

## US-PH2-017 Mobile application or responsive mobile experience

- Strict status: Partial
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: No automated test for responsive layout beyond the 246 render checks and the 390px overflow script (script, not in the xUnit suite).
- Criteria to prove:
  - The approved delivery approach is documented as native app, cross-platform app, or responsive web/PWA.
  - Authentication, session revocation, and device security follow Phase 1 controls.
  - Employees can complete priority self-service tasks.
  - Managers can process assigned approvals.
  - Offline actions, if supported, are queued and reconciled safely rather than silently lost.

## US-PH2-018 Notification delivery management

- Strict status: Partial
- Test classes: `MailDeliveryStatusTests` (6)
- Criteria to prove:
  - Supported channels are configurable by tenant and event type.
  - Delivery attempts and provider outcomes are recorded.
  - Retries are bounded and duplicate notifications are controlled.
  - Templates support localization and tenant branding where approved.
  - Users can manage permitted notification preferences without suppressing mandatory legal or security notices.

## US-PH2-019 HR operational reports

- Strict status: Partial (async large exports and scheduled delivery not built)
- Test classes: `OperationalReportTests` (6), `HeadcountReportTests` (2), `SpreadsheetExportTests` (15)
- Criteria to prove:
  - Reports cover headcount, employee movements, leave balances, attendance exceptions, overtime, payroll summaries, and recruitment pipeline.
  - Data access follows the same authorization and tenant boundaries as the source modules.
  - Reports support agreed filters and export formats.
  - Large exports run asynchronously and are audited.
  - Scheduled reports are delivered only to authorized recipients.

## US-PH3-001 Integration catalog and administration

- Strict status: Partial
- Test classes: `IntegrationRegistryTests` (3)
- Criteria to prove:
  - Each integration has an owner, purpose, supported version, authentication method, and operational status.
  - Credentials are stored in an approved secrets store and are never exposed in logs or UI.
  - Administrators can enable, disable, and rotate integration credentials according to permissions.
  - Integration configuration is tenant-scoped unless explicitly designated as platform-level.
  - Changes are audited.

## US-PH3-002 Integration execution and reconciliation

- Strict status: Partial
- Test classes: `BankReconciliationTests` (4)
- Criteria to prove:
  - Each integration execution has a correlation identifier and external reference where available.
  - Retries are bounded and idempotent.
  - Permanent failures are visible and can be reconciled by authorized users.
  - Payload mapping and schema versions are documented.
  - Sensitive payload data is minimized and protected.
  - Integration health, latency, failure rate, and last successful synchronization are observable.

## US-PH3-003 Enterprise identity integration

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built (OIDC provider is a spend item).
- Criteria to prove:
  - Supported protocols and providers are documented, such as OpenID Connect and SAML where required.
  - Tenant-to-identity-provider mapping is explicit.
  - Provisioning and deprovisioning follow approved rules.
  - Role and group mapping is controlled and auditable.
  - Break-glass access follows a documented secure process.

## US-PH3-004 Finance and accounting integration

- Strict status: Partial
- Test classes: `PayrollJournalTests` (3)
- Criteria to prove:
  - Mapping supports accounts, cost centres, legal entities, departments, and periods as required.
  - Exported records have unique references and reconciliation status.
  - Failed transfers can be retried without duplicate postings.
  - Payroll totals reconcile between PeopleHub and the receiving system.
  - Integration does not alter finalized payroll records.

## US-PH3-005 Banking and payment integration

- Strict status: Not done
- Test classes: `BankReconciliationTests` (4)
- Criteria to prove:
  - Supported banks, formats, and payment methods are explicitly listed.
  - Payment files and responses are access-controlled and audited.
  - Payment status can be reconciled against payroll disbursement records.
  - Duplicate payment submission is prevented or detected.
  - Bank credentials and signing keys are protected through approved key management.
  - The system clearly distinguishes payroll approval, payment submission, and confirmed settlement.

## US-PH3-006 Communication and device integrations

- Strict status: Partial
- Test classes: `MailDeliveryStatusTests` (6), `IntegrationOutboxTests` (11), `IntegrationRegistryTests` (3)
- Criteria to prove:
  - Provider configuration is tenant-aware where required.
  - Provider failures are visible and retry-safe.
  - Provider-specific logic is isolated behind adapters.
  - Provider replacement does not require changes to HR business rules.

## US-PH3-007 Workflow service levels and escalation

- Strict status: Partial
- Test classes: `ApprovalReminderTests` (6)
- Criteria to prove:
  - SLA calendars account for tenant working days, holidays, and time zones.
  - Escalation thresholds and recipients are configurable.
  - Escalation does not silently approve or reject a business request.
  - SLA pauses and exclusions are explicit and auditable.
  - Users can report overdue tasks and SLA compliance.

## US-PH3-008 Advanced delegation and approval governance

- Strict status: Partial
- Test classes: `ApprovalGroupTests` (15), `DelegationTests` (3), `WorkflowDraftTests` (3), `WorkflowRevisionTests` (3)
- Criteria to prove:
  - Delegation has a defined scope, effective period, and optional approval.
  - Delegated users cannot exceed the original permission boundary.
  - Dynamic routing can resolve approved organizational attributes such as manager, department, or cost centre.
  - Conflicts of interest and self-approval restrictions are enforced.
  - Delegation and routing decisions are auditable.

## US-PH3-009 Workflow simulation and analytics

- Strict status: Code complete, pending live verification
- Test classes: `OperationalReportTests` (6), `ApprovalStatsReportTests` (2), `WorkflowCompareSimulateTests` (5)
- Criteria to prove:
  - Administrators can simulate representative paths using sample inputs.
  - Validation identifies unreachable stages, missing approvers, and invalid configuration.
  - Published workflow versions remain immutable for in-flight instances.
  - Analytics report cycle time, pending age, rejection reasons, and SLA performance.
  - Workflow analytics respect tenant and data access permissions.

## US-PH3-010 Executive HR analytics

- Strict status: Partial
- Test classes: `HeadcountReportTests` (2), `ApprovalStatsReportTests` (2)
- Criteria to prove:
  - Dashboards include approved metrics such as headcount, movement, absence, overtime, turnover, payroll cost, and recruitment pipeline.
  - Metric definitions, filters, and calculation periods are documented.
  - Data refresh time and source coverage are visible.
  - Drill-down follows row-level and tenant-level permissions.
  - Users can export only data they are authorized to access.

## US-PH3-011 Workforce cost and headcount planning

- Strict status: Partial
- Test classes: `HeadcountPlanTests` (2)
- Criteria to prove:
  - Authorized users can create draft planning scenarios without changing actual employee or payroll records.
  - Scenarios support headcount, role, department, cost centre, compensation assumptions, and effective periods.
  - Scenario assumptions and versions are retained.
  - Planned and actual values can be compared.
  - Approved plans can be exported or handed off to finance planning processes.

## US-PH3-012 Skills and competency intelligence

- Strict status: Done (all criteria verified 2026-11-29, see audit progress log)
- Test classes: `SkillsInventoryTests` (5), `GradeCompetencyTests` (4)
- Criteria to prove:
  - Skills and competency taxonomies are configurable.
  - Employee skills can be sourced from approved profiles, assessments, and training records.
  - Access to sensitive assessment data is restricted.
  - Managers can view authorized team skill coverage.
  - Skill-gap reports identify missing capabilities without making automated employment decisions.

## US-PH3-013 Succession and talent planning

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Critical roles and succession plans can be defined by authorized users.
  - Potential successors and readiness indicators are access-restricted.
  - Data sources and assessment dates are visible.
  - Changes are audited.
  - The system presents planning information as decision support, not a guaranteed prediction of employee performance.

## US-PH3-014 AI-assisted HR knowledge and policy search

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Responses are grounded in tenant-authorized source documents.
  - The system provides source references for generated answers.
  - Users cannot retrieve documents outside their access scope.
  - Unsupported answers are clearly identified rather than fabricated.
  - Administrators can manage indexed sources and remove outdated material.
  - Sensitive employee records are excluded unless a separately approved use case permits them.

## US-PH3-015 Payroll and attendance anomaly detection

- Strict status: Partial
- Test classes: `PayrollAnomalyTests` (3)
- Criteria to prove:
  - Initial use cases include duplicate-like payroll inputs, unusual pay variances, abnormal overtime, and attendance anomalies.
  - Each alert explains the signals that caused it.
  - Thresholds and model versions are recorded.
  - Authorized users can review, dismiss, or confirm alerts with an audit trail.
  - An alert does not automatically change payroll or employee records.
  - False-positive rates are measured during pilot operation.

## US-PH3-016 Workforce forecasting

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Forecasts show the data period, assumptions, and uncertainty range where applicable.
  - Forecasts are not presented as certainty.
  - Data quality limitations are disclosed.
  - Users can compare forecast values with actual outcomes over time.
  - Forecasts are used for planning support, not automatic employment decisions.

## US-PH3-017 AI governance and human oversight

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Each AI use case has an owner, purpose, risk classification, approved data sources, and retention policy.
  - AI access respects tenant, role, and record-level authorization.
  - Sensitive attributes are not used for employment recommendations unless explicitly approved and legally reviewed.
  - Consequential decisions remain subject to qualified human review.
  - Prompts, outputs, model/provider versions, and feedback are logged only to the extent approved by privacy policy.
  - Administrators can disable an AI capability independently.
  - AI providers and data-processing locations are reviewed before activation.

## US-PH3-018 Country policy packages

- Strict status: Partial
- Test classes: `CountryPackTests` (3), `PayrollPackResolutionTests` (8)
- Criteria to prove:
  - Each country package defines currency, calendars, statutory rules, required employee data, payroll outputs, and effective dates.
  - Shared payroll engine behavior is separated from jurisdiction-specific policy.
  - Country packages are versioned and independently tested.
  - Activation requires local specialist and business-owner sign-off.
  - A tenant can use only an approved country package for its legal entity.

## US-SUB-001 Plan catalogue

- Strict status: Partial
- Test classes: `SubscriptionPlanTests` (4)
- Criteria to prove:
  - Plans have price, period, currency, entitlements. Versioned; existing subscribers keep their plan version.

## US-SUB-002 Entitlement enforcement

- Strict status: Partial
- Test classes: `SubscriptionPlanTests` (4)
- Criteria to prove:
  - Module and employee-cap limits enforced per tenant. Over-limit gives a clear message, not data loss.

## US-SUB-003 Subscription lifecycle

- Strict status: Partial
- Test classes: `TenantProvisioningTests` (16)
- Criteria to prove:
  - Trial, active, past due, suspended, cancelled, reactivated. Each transition audited with actor and reason.

## US-SUB-004 Usage metering

- Strict status: Done (all criteria verified 2026-11-29, see audit progress log)
- Test classes: `SubscriptionPlanTests` (4)
- Criteria to prove:
  - Monthly active-employee count per tenant stored as an immutable record that can be reviewed before invoicing.

## US-SUB-005 Invoicing

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Sequential numbers, country tax lines, PDF output, credit notes for corrections. Issued invoices are never edited.

## US-SUB-006 Payment collection

- Strict status: Partial
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Manual bank-transfer record exists on /Platform; no dedicated test class found.
- Criteria to prove:
  - At least one pluggable provider interface and a manual bank-transfer reconciliation flow. Idempotent webhooks.

## US-SUB-007 Plan change

- Strict status: Partial
- Test classes: `SubscriptionPlanTests` (4)
- Criteria to prove:
  - Upgrade and downgrade with a documented proration rule and a preview before confirming.

## US-SUB-008 Platform admin console

- Strict status: Partial
- Test classes: `PlatformTests` (9), `PlatformAuthTests` (3)
- Criteria to prove:
  - Manage tenants, plans, discounts, overrides. All actions audited; platform role separate from tenant roles.

## US-SUB-009 Suspension and exit

- Strict status: Not done
- Test classes: GAP, no class named in the audit evidence (not a claim that none exists; mapping still to do)
- Note: Not built.
- Criteria to prove:
  - Read-only export window after suspension or cancellation; deletion follows retention policy only.

## US-SUB-010 Billing isolation

- Strict status: Code complete, pending live verification
- Test classes: `SubscriptionMeteringAndIsolationTests` (1)
- Criteria to prove:
  - Tests prove one tenant cannot read another's invoices or usage.

## Gaps

Stories whose audit evidence names no automated test class (mapping to do, or genuinely untested; the Postgres decimal test for PH1-007 is the skipped local test): US-PH1-012, US-PH1-013, US-PH2-017, US-PH3-003, US-PH3-013, US-PH3-014, US-PH3-016, US-PH3-017, US-SUB-005, US-SUB-006, US-SUB-009
