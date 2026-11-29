# Final strict re-audit of the 60 stories (2026-11-29)

Strict rule (Ahmed, relayed by Main 11:17 PM): Done means every acceptance criterion is met. Partial is never relabelled Done. All defaults named here are illustrative, not legally validated (Egypt law unverified), configurable, and recorded in the audit doc for review.

Production at the time of writing: commit d7843c9 (CI green, Render deploy live). Last full gate: 130 classes, 814 tests, 812 passed, 1 skipped, 0 failed.

## Result

| Class | Stories |
|---|---|
| done | 1 |
| config-default (built, criteria still open) | 11 |
| deferred-paid / deferred-external | 22 |
| specialist-label | 7 |
| owner-decision pending | 8 |
| open: free work not finished | 11 |

Finding: the four-type closure is NOT complete. Two extra groups remain: "owner-decision pending" (needs a decision or an owner-side step such as the Neon RLS run) and "open: free work not finished" (free, no spend, not yet built or not fully met). They are listed explicitly rather than relabelled.

## Per story

| Story | Strict status | Class | Built / remaining |
|---|---|---|---|
| US-PH1-001 | Tenant lifecycle | config-default (built, criteria still open) | Lifecycle audit built; retention/legal-hold default built under PH1-005; actual deletion policy is owner-side. |
| US-PH1-002 | Tenant data isolation | owner-decision pending | Postgres RLS (stage 5) script unapplied; needs the Neon branch run. Not exercised on Postgres. |
| US-PH1-003 | Tenant-aware identity and authorization | deferred-paid / deferred-external | Platform 2FA, per-tenant reset built. SSO needs an OIDC provider (deferred, paid). |
| US-PH1-004 | Tenant-specific configuration | open: free work not finished | Per-tenant settings cache built; remaining holiday defaults per new tenant are deliberately not seeded (country-specific). Needs owner view on whether that satisfies the criterion. |
| US-PH1-005 | Sensitive-data protection | config-default (built, criteria still open) | Retention + legal hold built (review only, no deletion). Deletion policy: owner; malware scanner: paid; Egyptian retention rule: specialist label. |
| US-PH1-006 | Authentication and session security | deferred-paid / deferred-external | Platform 2FA optional built. SSO, device binding deferred. |
| US-PH1-007 | Payroll financial precision | done | Every acceptance criterion met; Postgres decimal test runs in CI only. |
| US-PH1-008 | Versioned payroll policies and calculation traceability | specialist-label | Effective-dated policy versions and sign-off need payroll accountant review. |
| US-PH1-009 | Payroll control and approval integrity | config-default (built, criteria still open) | Optional distinct approvers built, default off (owner chooses default). |
| US-PH1-010 | Durable background processing | deferred-paid / deferred-external | External scheduler needs Render Starter (paid). Internal scheduler stays. |
| US-PH1-011 | Operational observability | deferred-paid / deferred-external | Durable telemetry/alerting/tracing needs a paid service. |
| US-PH1-012 | Backup and recovery | owner-decision pending | RPO/RTO targets and key custody are owner decisions. Backup and weekly restore drill exist. |
| US-PH1-013 | Release and deployment governance | deferred-paid / deferred-external | Staging and automated deploy approval are owner/paid. Deploys stay manual. |
| US-PH2-001 | Leave accrual policies | open: free work not finished | Decimal balances, monthly accrual, proration in balances built. Part-day payroll proration still open (AbsentDays integer). |
| US-PH2-002 | Hourly and partial-day leave | open: free work not finished | Half-day and hourly requests built. Payroll for part days still open. |
| US-PH2-003 | Leave carry-forward and expiry | open: free work not finished | Carry-forward and expiry at rollover built and ledgered; remaining criteria in row not fully re-verified as met. |
| US-PH2-004 | Leave encashment | config-default (built, criteria still open) | Days-only encashment approval built, default 0 = off. Payout rate/amount/payroll link: specialist label + owner. |
| US-PH2-005 | Attendance policy and exception completion | config-default (built, criteria still open) | Category grace built, unset by default. Rounding rules and overtime-eligibility policy not built. |
| US-PH2-006 | Mobile attendance capture | deferred-paid / deferred-external | Deferred by owner (GPS, no paid infra). |
| US-PH2-007 | Biometric device integration | deferred-paid / deferred-external | External: not tested on real hardware. |
| US-PH2-008 | Overtime management | config-default (built, criteria still open) | Caps and rates configurable (defaults 8 h, 1.5x, 2x). Pre/post-approval rules not built. |
| US-PH2-009 | Payroll proration | specialist-label | Joining-month proration built, default off. Leaving-month and 30-day basis need payroll specialist. |
| US-PH2-010 | Salary structures and compensation changes | open: free work not finished | Allowance bands and publish lifecycle built; remaining criteria listed in progress log unit 4 (derived/formula components, publisher separation). |
| US-PH2-011 | Retroactive payroll adjustments | specialist-label | Automatic multi-period retro recompute deliberately not built; payroll specialist/owner. |
| US-PH2-012 | Egypt payroll localization package | specialist-label | Egypt pack is illustrative; legal validation needed. |
| US-PH2-013 | End-of-service and termination settlement | specialist-label | Settlement estimator only; approval and payout need specialist/owner. |
| US-PH2-014 | Recruitment workflow | deferred-paid / deferred-external | CV upload built (files in DB). CV parsing and job-portal posting are paid/external. |
| US-PH2-015 | Benefits administration | config-default (built, criteria still open) | Internal claims record built. Payroll linkage owner decision. |
| US-PH2-016 | Employee self-service | open: free work not finished | Many self-service views exist; further small views not specified in the audit as criteria met. |
| US-PH2-017 | Mobile application or responsive experience | deferred-paid / deferred-external | Responsive layout done and design improved; native mobile app deferred/paid. |
| US-PH2-018 | Notification delivery management | deferred-paid / deferred-external | Live email off (Brevo credential reset is owner-side); push/SMS paid. |
| US-PH2-019 | HR operational reports | open: free work not finished | Document expiry report added; other report types need requirements. |
| US-PH3-001 | Integration catalog and administration | deferred-paid / deferred-external | Integration registry built (no secrets stored). Real adapters need contracts, credentials, secrets store (spend). |
| US-PH3-002 | Integration execution and reconciliation | deferred-paid / deferred-external | Real adapters and scheduled worker external/paid. |
| US-PH3-003 | Enterprise identity integration | deferred-paid / deferred-external | Needs an OIDC provider. |
| US-PH3-004 | Finance and accounting integration | deferred-paid / deferred-external | Accounting posting external/deferred. |
| US-PH3-005 | Banking and payment integration | deferred-paid / deferred-external | Bank files/APIs deferred by owner. |
| US-PH3-006 | Communication and device integrations | deferred-paid / deferred-external | SMS/push providers paid. |
| US-PH3-007 | Workflow service levels and escalation | config-default (built, criteria still open) | Escalation notice built (role HRManager, off until hours set). Business-hours/holiday SLA calendar not built. |
| US-PH3-008 | Advanced delegation and approval governance | config-default (built, criteria still open) | Draft/publish and comparison built. No second-person publish rule, no effective-dating. |
| US-PH3-009 | Workflow simulation and analytics | open: free work not finished | What-if simulation built; analytics beyond it not built. |
| US-PH3-010 | Executive HR analytics | deferred-paid / deferred-external | Forecasting deferred (ENT-006). |
| US-PH3-011 | Workforce cost and headcount planning | config-default (built, criteria still open) | Read-only headcount vs target with illustrative gap cost; forecasting/scenarios deferred. |
| US-PH3-012 | Skills and competency intelligence | open: free work not finished | Skills inventory and gap view built; remaining criteria in the progress-log entry not met. |
| US-PH3-013 | Succession and talent planning | deferred-paid / deferred-external | Deferred (ENT-006). |
| US-PH3-014 | AI-assisted HR knowledge and policy search | deferred-paid / deferred-external | Needs a model service (paid). |
| US-PH3-015 | Payroll and attendance anomaly detection | config-default (built, criteria still open) | Thresholds configurable (30%, 240 min, 3 days, 40 h); no scoring/ML or case workflow. |
| US-PH3-016 | Workforce forecasting | deferred-paid / deferred-external | Deferred (ENT-006). |
| US-PH3-017 | AI governance and human oversight | deferred-paid / deferred-external | Deferred with AI items. |
| US-PH3-018 | Country policy packages | specialist-label | Second country packs need specialist validation. |
| US-SUB-001 | Plan catalogue | owner-decision pending | Plans built with placeholder price, no seed. Real prices/entitlements: owner. |
| US-SUB-002 | Entitlement enforcement | owner-decision pending | Employee limit enforced (Active + OnLeave); other gating and grace behaviour owner. |
| US-SUB-003 | Subscription lifecycle | owner-decision pending | Suspend/reactivate exist; billing states need owner pricing. |
| US-SUB-004 | Usage metering | open: free work not finished | Monthly usage record built manually; automatic monthly capture via internal scheduler and other meters not built. |
| US-SUB-005 | Invoicing | specialist-label | Tax lines and legal invoice format need specialist; numbering owner. |
| US-SUB-006 | Payment collection | deferred-paid / deferred-external | Payment provider paid. Bank-transfer note built, not payment processing. |
| US-SUB-007 | Plan change | owner-decision pending | Plan change works; proration rule owner decision. |
| US-SUB-008 | Platform admin console | owner-decision pending | Console built; discounts/overrides need owner decisions. |
| US-SUB-009 | Suspension and exit | owner-decision pending | Export window and deletion policy owner. |
| US-SUB-010 | Billing isolation | open: free work not finished | Billing tables platform-only and tested; Postgres RLS verification pending Neon run; no company-facing billing view. |

## Definition of done check

Definition of done, as relayed by Main: Ahmed confirmed his own definition ("صح", 23:17 Nov 27): done = implemented, tested with test cases written, and live on production. It is applied strictly here, together with "every acceptance criterion met". (An earlier version of this section called it a hypothesis; Main corrected that on 2026-11-29.)

- Holds fully (strict done, tested, live): 1 of 60 (US-PH1-007).
- Built and live in part (everything in this repo is deployed from main): the built parts of the Partial stories are live, with tests named in the Evidence column of docs/BACKLOG-AUDIT-2026-11-27.md. The remaining criteria are not implemented.
- "Test cases documented per story": no such per-story document exists. TRACEABILITY.md has no user-story IDs. Tests are named per feature in the Evidence column only. Writing a per-story test-case document is free work that is still open.
- Stories that cannot hold without spend, an owner decision or specialist review are listed above and stay as labelled.

Evidence column per story (from the audit table):

- US-PH1-001: TenantProvisioner/TenantAdminService, /Platform UI, migration PlatformUsers; TenantProvisioningTests, PlatformAuthTests
- US-PH1-002: AppDbContext query filters + stamping; TenantAuditTests, TenantIsolationTests, MaintenanceIsolationTests; per-tenant unique indexes
- US-PH1-003: tenant_id claim, per-tenant AppUser email, platform vs customer sign-in split; TenantIsolationTests, PlatformAuthTests
- US-PH1-004: Settings, workflows, leave types are tenant rows (TenantAuditTests same-key test); new tenants get their own roles, workflows, leave types
- US-PH1-005: AES-256-GCM field encryption (ADR-0021; FieldEncryptionTests, SensitiveFieldTests), field grants, private files
- US-PH1-006: Sessions, 5-failure lock, TOTP with replay guard and recovery codes, step-up; SessionTests, AuthThrottlingTests, StepUpTests
- US-PH1-007: Migration DecimalMoney (decimal(18,2) on Postgres), ADR-0015; Postgres.PostgresDecimalTests (skipped locally, runs in CI)
- US-PH1-008: Immutable inputs, policy version, hash; PayrollTests, PayrollPackResolutionTests, CountryPackTests
- US-PH1-009: PayrollControlIntegrityTests (9), separate final approver, append-only audit
- US-PH1-010: ScheduledJobState with DB lease and run records (ARC-004); ScheduledJobTests
- US-PH1-011: Health endpoints, request metrics, OpenMetrics formatter, correlation IDs; OpenMetricsTests, RequestMetricsTests, OperationsProjectionTests
- US-PH1-012: Daily GPG-encrypted pg_dump from a private repo workflow, weekly restore drill (SEC-009, BLUEPRINT)
- US-PH1-013: .github/workflows/ci.yml builds and runs the suite on every push; migrations for both providers; docs per unit
- US-PH2-001: LeavePolicyService, admin page, annual policy sets opening entitlement; LeavePolicyTests
- US-PH2-002: None (LEV-002)
- US-PH2-003: Policy fields and MaxCarryOver exist; not applied at year end
- US-PH2-004: Settlement estimate (LEV-005)
- US-PH2-005: Missing-punch inbox, corrections, month lock, flexible hours, rotating shifts, holiday calendars; AttendanceExceptionTests, ShiftRotationTests, HolidayCalendarTests
- US-PH2-006: None (ATT-006, ENT-005)
- US-PH2-007: ZKTeco ingestion, append-only punches, idempotent processing, device bridge; AttendanceEvidenceTests
- US-PH2-008: OvertimeRequest with approval, weighted hours into payroll
- US-PH2-009: Settlement proration fixed (PAY-003)
- US-PH2-010: SalaryStructures.cs, SalaryStructureTests
- US-PH2-011: PayrollAdjustments.cs, PayrollAdjustmentTests
- US-PH2-012: CountryPacks.cs, pack EG-DEMO-2026-v1 (illustrative); CountryPackTests
- US-PH2-013: Estimator and view (PAY-012); SettlementRegressionTests
- US-PH2-014: Requisitions, pipeline, interviews, offers; RecruitmentRequisitionTests, RecruitmentInterviewTests, RecruitmentOfferTests
- US-PH2-015: BenefitService, plans, enrolment, allocation; BenefitTests, BenefitAllocationTests
- US-PH2-016: Profile, leave, attendance, advance, overtime, documents, grievances, letters; LetterTests
- US-PH2-017: Responsive CSS, tests/browser/mobile-viewport.cjs at 390px, EN/AR
- US-PH2-018: In-app notifications, email outbox with delivery states; MailDeliveryStatusTests
- US-PH2-019: ReportService, ReportBuilderService, headcount/turnover, approval statistics; HeadcountReportTests, SpreadsheetExportTests
- US-PH3-001: IntegrationRegistry.cs; Integrations page; IntegrationRegistryTests (3). Registry built, see progress log.
- US-PH3-002: Outbox with retry, dead-letter, reconciliation counts; BankReconciliationTests (manual evidence)
- US-PH3-003: None (ENT-004)
- US-PH3-004: Cost-centre journal projection and CSV; PayrollJournalTests
- US-PH3-005: Manual reconciliation evidence only
- US-PH3-006: Email outbox, ZKTeco bridge
- US-PH3-007: ApprovalReminders (WFL-001); ApprovalReminderTests
- US-PH3-008: Delegation, reassignment, quorum, versioned definitions; DelegationTests, ApprovalGroupTests, WorkflowRevisionTests
- US-PH3-009: Approval statistics report; ApprovalStatsReportTests
- US-PH3-010: Headcount, turnover, payroll cost trend
- US-PH3-011: Target headcount, training cost summary, cost-centre projection
- US-PH3-012: GradeCompetencyTests: frameworks per grade only
- US-PH3-013: None
- US-PH3-014: None
- US-PH3-015: /PayrollAnomalies?id=<run>: read-only rule flags (net change vs previous run, late minutes, absent days, overtime hours, non-positive net, deductions above gross); PayrollAnomalyTests
- US-PH3-016: None
- US-PH3-017: None
- US-PH3-018: Pack interface and Egypt pack in Domain/Modules/Payroll/CountryPacks.cs; CountryPackTests, PayrollPackResolutionTests
- US-SUB-001: Plan table, add plan on /Platform (placeholder prices, limit on active employees)
- US-SUB-002: Active-employee limit blocks adding a new employee; no plan or limit 0 = unlimited
- US-SUB-003: Tenant lifecycle and /Platform console (stage 3)
- US-SUB-004: Monthly active-employee record per company, written once, never changed; recorded on demand from /Platform
- US-SUB-005: None
- US-SUB-006: Manual bank-transfer record on /Platform (amount, reference, date; audited)
- US-SUB-007: Audited plan assignment/change with reason on /Platform
- US-SUB-008: Tenant lifecycle and /Platform console (stage 3)
- US-SUB-009: None
- US-SUB-010: Billing tables are platform-only (not tenant-owned), guarded by platform staff; model checks in TenantAudit and TenantIsolation tests

## Update (2026-11-29, later): open-free stories built
Ten of the open free stories are now code complete locally (PH2-001/002/003, PH1-004, PH2-010, PH2-016, PH3-009, PH3-012, SUB-004, SUB-010); PH2-019 stays Partial. None is Done until deployed and verified live. Details, defaults and gate evidence: BACKLOG-AUDIT-2026-11-27.md progress log. Test cases: TEST-CASES-PER-STORY.md.
