# Alert rules (PH1-011)

Alert rules for critical service and job failures, defined against the OpenMetrics output of the `/metrics` endpoint (off unless `METRICS_TOKEN` is configured; then `Authorization: Bearer <token>`).

Free-tier limitation: there is no external alert delivery. These rules are defined here and reviewed manually by scraping `/metrics` (or by pointing any Prometheus-compatible scraper with an alerting rule file at the endpoint). Thresholds are illustrative, not final.

Machine-readable convention: every rule lists the metric or metrics it evaluates as `- metric: <name>` lines, so a test (TC-PH1-011-2-2) can assert every documented metric is actually emitted by the formatter. A rule evaluated outside the metrics output uses `- check:` instead.

## ALERT JobDeadLettered

- metric: peoplehub_job_deadlettered
- condition: `>= 1` for any job
- severity: critical
- action: open the Diagnostics jobs page, read the error type and correlation id, fix the cause, then requeue the job (HR admin, step-up). A dead-lettered job does not run again until requeued.

## ALERT JobRepeatedFailure

- metric: peoplehub_job_consecutive_failures
- condition: `>= 3` for any job (below the dead-letter maximum of 5, so a human looks before the retry budget is spent)
- severity: warning
- action: find the run's log entries by its correlation id on the Diagnostics jobs page and check whether the failure is transient (heals itself) or permanent (configuration or validation; those dead-letter on the first failure).

## ALERT JobStaleSuccess

- metric: peoplehub_job_last_success_age_seconds
- condition: `> 86400` for any job that is expected to run daily (no successful run in 24 hours). Note: this series only exists after a success in the current process; an absent series after a restart means "unknown", not "stale".
- severity: warning
- action: check whether the host was asleep (free tier) or the job is leased by a crashed run; the lease frees itself when it passes.

## ALERT JobFailuresTotal

- metric: peoplehub_job_failures_total
- condition: increases by `>= 5` over 1 hour across all jobs (process-local counter; resets on restart)
- severity: warning
- action: correlate with deploys and with peoplehub_job_consecutive_failures to find the failing job.

## ALERT RequestErrorRate

- metric: peoplehub_http_server_errors_total
- metric: peoplehub_http_server_requests_total
- condition: ratio of errors to requests `> 0.05` over 15 minutes for any route with traffic
- severity: critical
- action: check the route's recent logs; if the errors follow a deploy, roll back per docs/STAGING.md (redeploy the previous known-good commit).

## ALERT ReadinessFailure

- check: `GET /health/ready` from an external probe (not a formatter metric, so no `metric:` line)
- condition: response is not `ready` for 3 consecutive checks 1 minute apart
- severity: critical
- action: the database is unreachable or the migration did not apply; check the Render deploy log and the database branch, then redeploy or roll back per docs/STAGING.md.

## Reference

- `peoplehub_job_runs_total{job}`: completed runs per job, persisted across restarts.
- Request duration and in-flight series (`peoplehub_http_server_duration_*`, `peoplehub_http_server_active_requests`) support the error-rate rule's context but have no alert of their own.
