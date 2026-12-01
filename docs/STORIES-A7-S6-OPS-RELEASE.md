# A7 stories: Sprint S6 operations and release (free scope)

Batch: A7, sprint S6 (Epics > Features > Sprints: E4.F1 platform operations; stories US-PH1-010, US-PH1-011, US-PH1-013). Written before any implementation, per the standing rule. Criteria from TEST-CASES-PER-STORY.md; strict statuses from FINAL-REAUDIT-2026-11-29.md.

Owner approval (2026-12-01, via Main): a second free Render web service and a Neon staging branch are approved for these three stories, free tier only. Stop and ask if anything needs a paid service. The Neon `staging` branch already exists (STAGING.md, ADR-0019, branch id br-tiny-mud-bci7x05e); the Render `peoplehub-staging` service is not created yet.

## Story US-PH1-010 part 2: retry policy, dead-letter and operator requeue

As an operator, I want failed background jobs to retry with a bounded policy, to stop retrying when the failure is permanent, and to be requeueable by an authorized operator, so that a transient fault heals itself and a permanent fault surfaces instead of looping forever.

Current state (ARC-004): ScheduledJobState persists lease, run records and consecutive failures; the lease stops concurrent runs; a crashed run frees itself when the lease passes; jobs are date-based and idempotent; TenantJobs runs each job per active company in its own scope. Nothing runs while the free-tier host sleeps (documented deviation).

Free scope (this batch):
- Bounded retry: a failed job is retried on the next scheduler wake up to a configurable maximum of consecutive failures (default 5, illustrative, not final).
- Transient vs permanent: the exception type decides; permanent failures (configuration and validation errors) skip remaining retries and go straight to dead-letter.
- Dead-letter: after the maximum consecutive failures the job is marked DeadLettered and excluded from automatic runs until an authorized operator (HR admin, step-up as for other admin actions) requeues it from the jobs page.
- Correlation: each job run records a correlation id in the run record and in structured logs, linking the run to its log entries.

Acceptance criteria (free part of the story's criteria):
- AC1: a job that fails transiently runs again on the next wake, up to the maximum, then dead-letters. Test: TC-PH1-010-2-1.
- AC2: a permanent failure dead-letters immediately without using the remaining retries. Test: TC-PH1-010-2-2.
- AC3: a dead-lettered job is not run automatically; an authorized operator can requeue it (failures counter reset, lease cleared) and it runs on the next wake. Test: TC-PH1-010-2-3.
- AC4: run records and logs for one run share one correlation id. Test: TC-PH1-010-2-4.

Out of scope (stays Partial): an external scheduler that runs jobs while the host sleeps needs Render Starter (paid). Durable queue semantics beyond the single-process loop (competing consumers) are not needed at one free instance.

Test cases:
- TC-PH1-010-2-1: transient failure increments ConsecutiveFailures and the job stays eligible while under the maximum.
- TC-PH1-010-2-2: permanent failure sets DeadLettered on the first failure.
- TC-PH1-010-2-3: a dead-lettered job is skipped by the scheduler; requeue clears the state and the next wake runs it.
- TC-PH1-010-2-4: the run record's correlation id appears in that run's log scope.

## Story US-PH1-011 part 2: job metrics and defined alerts

As an operator, I want job failures and scheduler health in the metrics output and alert rules written down against those metrics, so that a failing job is visible and someone knows when to look.

Current state: /health/ready and health endpoints exist; request metrics and an OpenMetrics formatter exist (OpenMetricsTests, RequestMetricsTests); correlation ids on requests exist; OperationsProjectionTests covers the operations view.

Free scope (this batch):
- Metrics: per-job counters (runs, failures, consecutive failures, dead-lettered flag) and last-success age in the OpenMetrics output, next to the existing request metrics.
- Alert rules: documented in the repo (docs/ALERTS.md): metric, threshold, severity, and the operator action for job dead-letter, repeated job failure, readiness failure, and request error rate. Free tier has no external alert delivery; the rules are defined against the metrics endpoint and reviewed manually (documented limitation, labelled illustrative).
- The operations/jobs page shows the dead-lettered state so an operator sees it without querying metrics.

Acceptance criteria (free part of the story's criteria):
- AC1: the metrics output includes job runs, failures, consecutive failures and dead-letter state per job. Test: TC-PH1-011-2-1.
- AC2: alert rules for critical service and job failures are written down with thresholds and actions, mapped to the exposed metrics. Test: TC-PH1-011-2-2 (doc review checklist, plus a test asserting each documented alert metric exists in the formatter output).
- AC3: the jobs page shows dead-lettered jobs. Test: TC-PH1-011-2-3 (covered by TC-PH1-010-2-3's page assertion).

Out of scope (stays Partial): durable telemetry, external alerting delivery and distributed tracing need a paid service.

Test cases:
- TC-PH1-011-2-1: OpenMetrics output contains per-job run/failure/dead-letter series after a forced failure.
- TC-PH1-011-2-2: every metric named in docs/ALERTS.md is emitted by the formatter (test parses ALERTS.md).

## Story US-PH1-013 part 2: staging environment and release flow

As the owner, I want a free staging service running the same code path as production, so that a release is verified on staging before it is deployed to production.

Free scope (this batch):
- Create Render web service `peoplehub-staging` (Free instance, auto-deploy Off, same repo and Docker runtime as production), per STAGING.md steps.
- Environment: same as production except `POSTGRES_CONNECTION` = the existing Neon `staging` branch string (app role, transferred dashboard to dashboard, never through chat, logs or the repo), `HR_SEED_PASSWORD` = a new generated value stored only in the vault, `METRICS_TOKEN` and email settings unset.
- Smoke: /health/ready on staging, sign in as the HR admin.
- Release flow written into STAGING.md: push to main, CI green on the exact SHA, manual deploy to staging, smoke, then manual deploy to production; rollback = redeploy the previous known-good commit via Manual Deploy > Deploy a specific commit; forward-fix preferred for data-affecting changes.
- Statuses updated in the audit and story trackers.

Acceptance criteria (free part of the story's criteria):
- AC1: staging is live on the free tier and serves /health/ready. Verification: manual check, recorded in the progress log.
- AC2: staging signs in with its own HR seed password, not the production one. Verification: manual check, recorded.
- AC3: the release flow (staging first, then production, with rollback guidance) is documented and followed for the next production deploy. Verification: doc + the next deploy's record.

Out of scope (stays Partial): automated deploy approval gates and auto-deploy pipelines are paid/process decisions; deploys stay manual.

Test cases: no xUnit (process and infrastructure, same as the existing note); the manual verification steps are recorded in the progress log with dates.

## Constraints for the whole batch
- No schema change for the metrics part. PH1-010 part 2 needs two columns on ScheduledJobState (dead-letter flag, correlation id): one EF migration for both providers. Production runs under RLS with a non-owner role, so the migration needs an owner-connection step flagged to Main before the production deploy; staging gets it first.
- Fictional data only; demo banner stays; no spend; secrets via the vault only; "illustrative, not legally validated" labels unchanged.
- Full regression gate before any code push; the gate restarts from zero on any code or test edit after it starts.
