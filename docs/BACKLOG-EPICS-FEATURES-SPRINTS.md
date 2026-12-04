# Backlog structure: Epics > Features > Sprints (2026-11-30)

Restructure of the 60 existing stories plus the 9 new items (NEW-01 to NEW-09), as Ahmed asked (WhatsApp 2026-11-30 00:12 and 00:13). **Docs only. Story IDs and statuses are unchanged** (statuses copied from `BACKLOG-AUDIT-2026-11-27.md`). New items are stories not yet started, with criteria in `STORIES-APPLY-NOW-9.md`.

Rule going forward: every new item gets a user story, acceptance criteria and test cases BEFORE implementation, and is filed here under an Epic, Feature and Sprint.

Sprint = planning bucket (order of work), not a time box. S0 to S8 are Group A (free). SB is Group B (needs paid service, owner credential, hardware or specialist review); see `STRICT-SPLIT-2026-11-29.md`. Payroll and legal items stay labelled "illustrative, not legally validated".

## Counts

| Epic | Stories | Features |
|---|---|---|
| E1 Multi-tenancy and platform | 9 | 3 |
| E2 Security and identity | 3 | 2 |
| E3 Subscriptions and billing | 9 | 3 |
| E4 Operations and reliability | 5 | 3 |
| E5 Leave and time off | 5 | 4 |
| E6 Attendance and overtime | 4 | 3 |
| E7 Payroll and compensation | 11 | 5 |
| E8 Talent and benefits | 5 | 3 |
| E9 Employee experience, reporting and delivery quality | 5 | 4 |
| E10 Workflow and approvals | 4 | 3 |
| E11 Integrations | 5 | 3 |
| E12 Analytics and intelligence | 4 | 2 |
| Total | 69 | |

| Sprint | Stories | Meaning |
|---|---|---|
| S0 | 4 | Delivered (Done) |
| S1 | 11 | A1: leave, attendance, SLA core, usage view |
| S2 | 9 | A2: commercial defaults and lifecycle |
| S3 | 4 | Tenant isolation proof and configuration |
| S4 | 6 | Leave rollover and payroll rules |
| S5 | 3 | Workflow SLA analytics and billing view |
| S6 | 5 | Operations, release and traceability |
| S7 | 4 | Experience and analytics |
| S8 | 4 | Remaining not-done (free) |
| SB | 19 | Blocked: paid, owner, specialist, hardware |

## Epics, Features, stories

### E1 Multi-tenancy and platform
**E1.F1 Tenant lifecycle and platform console** (2)
- US-PH1-001 Tenant lifecycle | Partial | S2
- US-SUB-008 Platform admin console | Partial | S2
**E1.F2 Isolation proof** (5)
- US-PH1-002 Tenant data isolation | Partial | S3
- US-PH1-003 Tenant-aware identity and authorization | Partial | SB
- US-SUB-010 Billing isolation | Code complete, pending live verification | S1
- NEW-01 Live two-tenant acceptance test | Not started | S3 | criteria in STORIES-APPLY-NOW-9.md
- NEW-02 app.tenant_id wiring and RLS (production on hold) | Not started | S3 | criteria in STORIES-APPLY-NOW-9.md
**E1.F3 Tenant configuration** (2)
- US-PH1-004 Tenant-specific configuration | Code complete, pending live verification | S1
- NEW-03 Tenant-keyed settings cache, holiday and shift defaults | Not started | S3 | criteria in STORIES-APPLY-NOW-9.md

### E2 Security and identity
**E2.F1 Data protection** (1)
- US-PH1-005 Sensitive-data protection | Partial | SB
**E2.F2 Authentication and SSO** (2)
- US-PH1-006 Authentication and session security | Partial | SB
- US-PH3-003 Enterprise identity integration | Not done | SB

### E3 Subscriptions and billing
**E3.F1 Plans, entitlements, lifecycle** (5)
- US-SUB-001 Plan catalogue | Partial | S2
- US-SUB-002 Entitlement enforcement | Partial | S2
- US-SUB-003 Subscription lifecycle | Partial | S2
- US-SUB-007 Plan change | Partial | S2
- US-SUB-009 Suspension and exit | Not done | S2
**E3.F2 Usage and billing view** (2)
- US-SUB-004 Usage metering | Done | S0
- NEW-07 Monthly usage metering and company billing view | Not started | S5 | criteria in STORIES-APPLY-NOW-9.md
**E3.F3 Invoicing and payments** (2)
- US-SUB-005 Invoicing | Not done | SB
- US-SUB-006 Payment collection | Partial | SB

### E4 Operations and reliability
**E4.F1 Background jobs and monitoring** (2)
- US-PH1-010 Durable background processing | Partial | S6 | part 2 criteria in STORIES-A7-S6-OPS-RELEASE.md
- US-PH1-011 Operational observability | Partial | S6 | part 2 criteria in STORIES-A7-S6-OPS-RELEASE.md
**E4.F2 Backup and recovery** (1)
- US-PH1-012 Backup and recovery | Partial | S2
**E4.F3 Release and onboarding** (2)
- US-PH1-013 Release and deployment governance | Partial | S6 | part 2 criteria in STORIES-A7-S6-OPS-RELEASE.md
- NEW-09 Onboarding smoke runbook | Not started | S6 | criteria in STORIES-APPLY-NOW-9.md

### E5 Leave and time off
**E5.F1 Accrual and entitlement** (1)
- US-PH2-001 Leave accrual policies | Code complete, pending live verification | S1
**E5.F2 Partial-day leave** (1)
- US-PH2-002 Hourly and partial-day leave | Code complete, pending live verification | S1
**E5.F3 Rollover** (2)
- US-PH2-003 Leave carry-forward and expiry | Code complete, pending live verification | S1
- NEW-05 Carry-forward and expiry at year rollover | Not started | S4 | criteria in STORIES-APPLY-NOW-9.md
**E5.F4 Encashment** (1)
- US-PH2-004 Leave encashment | Partial | S4

### E6 Attendance and overtime
**E6.F1 Attendance policy** (1)
- US-PH2-005 Attendance policy and exception completion | Partial | S1
**E6.F2 Capture channels** (2)
- US-PH2-006 Mobile attendance capture | Not done | S8
- US-PH2-007 Biometric device integration | Partial | SB
**E6.F3 Overtime** (1)
- US-PH2-008 Overtime management | Partial | S1

### E7 Payroll and compensation
**E7.F1 Policy, precision and control** (3)
- US-PH1-007 Payroll financial precision | Done | S0
- US-PH1-008 Versioned payroll policies and calculation traceability | Partial | SB
- US-PH1-009 Payroll control and approval integrity | Partial | S2
**E7.F2 Proration and settlement** (3)
- US-PH2-009 Payroll proration | Partial | S4
- US-PH2-013 End-of-service and termination settlement | Partial | S4
- NEW-04 Part-day payroll proration | Not started | S1 | criteria in STORIES-APPLY-NOW-9.md
**E7.F3 Structures and adjustments** (2)
- US-PH2-010 Salary structures and compensation changes | Code complete, pending live verification | S1
- US-PH2-011 Retroactive payroll adjustments | Partial | SB
**E7.F4 Country packs** (2)
- US-PH2-012 Egypt payroll localization package | Partial | SB
- US-PH3-018 Country policy packages | Partial | SB
**E7.F5 Anomaly detection** (1)
- US-PH3-015 Payroll and attendance anomaly detection | Partial | S4

### E8 Talent and benefits
**E8.F1 Recruitment** (1)
- US-PH2-014 Recruitment workflow | Partial | SB
**E8.F2 Benefits** (1)
- US-PH2-015 Benefits administration | Partial | S4
**E8.F3 Skills, succession, planning** (3)
- US-PH3-011 Workforce cost and headcount planning | Partial | S7
- US-PH3-012 Skills and competency intelligence | Done | S0
- US-PH3-013 Succession and talent planning | Not done | S8

### E9 Employee experience, reporting and delivery quality
**E9.F1 Self-service and mobile** (2)
- US-PH2-016 Employee self-service | Done | S0
- US-PH2-017 Mobile application or responsive experience | Partial | S7
**E9.F2 Notifications** (1)
- US-PH2-018 Notification delivery management | Partial | SB
**E9.F3 HR reports** (1)
- US-PH2-019 HR operational reports | Partial | S7
**E9.F4 Traceability (delivery quality)** (1)
- NEW-08 Per-story test-case document | Not started | S6 | criteria in STORIES-APPLY-NOW-9.md

### E10 Workflow and approvals
**E10.F1 Service levels** (2)
- US-PH3-007 Workflow service levels and escalation | Partial | S1
- NEW-06 Business-hours SLA, escalation, analytics | Not started | S5 | criteria in STORIES-APPLY-NOW-9.md
**E10.F2 Governance and delegation** (1)
- US-PH3-008 Advanced delegation and approval governance | Partial | S5
**E10.F3 Simulation and analytics** (1)
- US-PH3-009 Workflow simulation and analytics | Code complete, pending live verification | S1

### E11 Integrations
**E11.F1 Catalog and execution** (2)
- US-PH3-001 Integration catalog and administration | Partial | SB
- US-PH3-002 Integration execution and reconciliation | Partial | SB
**E11.F2 Finance, banking** (2)
- US-PH3-004 Finance and accounting integration | Partial | SB
- US-PH3-005 Banking and payment integration | Not done | SB
**E11.F3 Communication and devices** (1)
- US-PH3-006 Communication and device integrations | Partial | SB

### E12 Analytics and intelligence
**E12.F1 Executive analytics and forecasting** (2)
- US-PH3-010 Executive HR analytics | Partial | S7
- US-PH3-016 Workforce forecasting | Not done | S8
**E12.F2 AI features and governance** (2)
- US-PH3-014 AI-assisted HR knowledge and policy search | Not done | SB
- US-PH3-017 AI governance and human oversight | Not done | S8

## Sprint plan

**S0 Delivered (Done)** (4): US-PH1-007, US-PH2-016, US-SUB-004, US-PH3-012

**S1 A1: leave, attendance, SLA core, usage view** (11): US-PH2-001, US-PH2-002, US-PH2-003, US-PH2-005, US-PH2-008, US-PH3-007, US-SUB-010, US-PH3-009, US-PH1-004, US-PH2-010, NEW-04

**S2 A2: commercial defaults and lifecycle** (9): US-SUB-001, US-SUB-002, US-SUB-003, US-SUB-007, US-SUB-008, US-SUB-009, US-PH1-001, US-PH1-009, US-PH1-012

**S3 Tenant isolation proof and configuration** (4): US-PH1-002, NEW-01, NEW-02, NEW-03

**S4 Leave rollover and payroll rules** (6): US-PH2-004, US-PH2-009, US-PH2-013, US-PH3-015, US-PH2-015, NEW-05

**S5 Workflow SLA analytics and billing view** (3): US-PH3-008, NEW-06, NEW-07

**S6 Operations, release and traceability** (5): US-PH1-010, US-PH1-011, US-PH1-013, NEW-08, NEW-09

**S7 Experience and analytics** (4): US-PH2-017, US-PH2-019, US-PH3-010, US-PH3-011

**S8 Remaining not-done (free)** (4): US-PH2-006, US-PH3-013, US-PH3-016, US-PH3-017

**S9 Platform upgrade (last)** (1): NEW-10 upgrade .NET 8 to .NET 10 (E9.F4). Story: `STORY-NEW-10-DOTNET-10-UPGRADE.md`. Do not start before the other sprints.

**SB Blocked: paid, owner, specialist, hardware** (19): US-PH1-003, US-PH1-006, US-PH3-003, US-PH1-005, US-PH1-008, US-PH2-012, US-PH3-018, US-PH2-007, US-PH2-011, US-PH2-014, US-PH2-018, US-PH3-001, US-PH3-002, US-PH3-004, US-PH3-005, US-PH3-006, US-PH3-014, US-SUB-005, US-SUB-006


## Update 2026-11-30 (batch A3, Sprint S4)
Stories, criteria and test cases for NEW-05, US-PH2-009 part 2 (leaving-month proration) and US-PH2-004 part 2 (end-of-service encashment amount) are in `STORIES-A3-ROLLOVER-LEAVING-PRORATION.md`, written before implementation. Statuses unchanged.

## Update 2026-11-30 (story NEW-10, Sprint S9, last)
Story, acceptance criteria and test cases for the .NET 8 to .NET 10 upgrade are in `STORY-NEW-10-DOTNET-10-UPGRADE.md`. It is the last story in the backlog and is not executed before the others. .NET 8 support ended on 2026-11-10.

## Update 2026-12-01 (batch A6b, Sprint S7)
Stories, criteria and test cases for US-PH2-017 part 2 (mobile layout audit beyond the sidebar), US-PH2-019 part 2 (report builder attendance and overtime datasets), US-PH3-010 part 2 (executive month-over-month summary) and US-PH3-011 part 2 (headcount plan cost summary) are in `STORIES-A6B-S7-EXPERIENCE-ANALYTICS.md`, written before implementation. Free slices only: no schema change, no owner decisions, forecasting and native mobile stay deferred. Statuses unchanged.

## Update 2026-12-04 (missions, differentiators D1-D3, remote work S15-S17)
Missions epic shipped 2026-12-04 (stories `STORIES-MISSIONS.md`, production live). Differentiators (`STORIES-DIFFERENTIATORS.md`, owner-approved 2026-12-04): D1 explainable payroll + what-if simulator (shipped), D2 PeopleHub-to-LedgerHub contract (in progress), D3 Telegram bot (blocked: needs the owner's BotFather token). Remote work epic E6 (`STORIES-REMOTE-WORK.md`, owner-approved 2026-12-04): **S15** remote policy + requests (single days and weekly pattern) + approval; **S16** attendance source Remote + views + payroll neutrality; **S17** location proof (IP allowlist, then opt-in GPS with consent and retention job) + notifications. Starts after D2. GPS stays off by default. Each sprint: stories first, tests, staging, production only on the owner's go.
