# RLS rollout (NEW-01 / NEW-02), fictional demo data, free tier

Status 2026-11-30: proven on the Neon test branch `rls-test`, then ENABLED ON PRODUCTION at 13:00 (EET) after a first attempt was rolled back (see Incident). Production runs 3f088de with the non-owner role ph_app_rls on the direct host, RLS_TENANT_CONTEXT=on, 116 policies. Verified live: login, dashboard, employees, payroll, plan, leave, attendance, settings, Platform console, and DB-level isolation as the app role (no tenant = 0 rows, tenant 2 sees none of tenant 1). The Neon owner role bypasses RLS by design (admin and rollback path).

## Proof on the test branch (direct endpoint, non-owner NOBYPASSRLS role `ph_app_rls`)
- Schema rebuilt by the app's own migrations (77), policy `docs/architecture/rls/postgres-rls.sql` applied to 116 tenant tables (FORCE on).
- App started with `RLS_TENANT_CONTEXT=on` as the non-owner role: startup seed, platform company creation (platform bypass), tenant login, `/Employees`, `/CompanyPlan`, `/Admin/Settings` for two throwaway companies all worked. No failed SQL in the log.
- Cross-company attempts from each of two throwaway companies against the demo company ids (19 attempts each): profile, edit, payslip, journal CSV and page, employee list, requests, database export, POST edit, POST approve, reject, cancel. No page showed demo data; the demo company rows were byte-identical (md5 of Employee and LeaveRequest rows) before and after.
- PG tests `PostgresTenantSessionTests` and `PostgresRlsTests` pass against the branch.
- Gap: the live check ran on a local app against the test branch, not on the production site (no staff credential was used on production).

## Production procedure (Ahmed approved, 2026-11-30 00:18, conditions: proof first, backup, verify, rollback)
1. Backup: Neon branch snapshot of `production` (console), note its name.
2. Create the app role (non-owner, NOSUPERUSER, NOBYPASSRLS), grant table and sequence privileges, then run `postgres-rls.sql` as the owner.
3. Change the Render `POSTGRES_CONNECTION` to the DIRECT host with the app role and set `RLS_TENANT_CONTEXT=on` (env change, flagged to Main). The pooled host cannot carry session settings and is refused by the app.
4. Verify immediately: login, dashboard, payroll for existing companies, Platform console.
5. If anything breaks: `rls-rollback.sql`, revert the env values, redeploy.

## Known limits
- The bypass is a session setting for platform staff and jobs (counted and logged), not a separate DB role and not a DB audit row. It guards against coding mistakes, not an attacker who can run arbitrary SQL as the app role.
- New companies get a default shift, not holiday copies (holidays differ by country).

## Incident 2026-11-30 (first production attempt, rolled back)
- Symptom: after switching production to the direct host and the non-owner role with RLS_TENANT_CONTEXT=on, the login page returned 500 after the 30 s command timeout. RLS policy had not been applied yet. Rolled back within minutes (original pooled owner connection restored); production healthy.
- Cause (reproduced on the test branch in Production mode, pool size 5): DbKeyRing ran CREATE TABLE IF NOT EXISTS "DataProtectionKeys" on every connection. That statement needs CREATE on the schema even when the table exists, which a non-owner role does not have, so the data protection key ring could not load. Development mode does not use this key ring, which is why the earlier local runs passed.
- Fix: DbKeyRing creates the table only when to_regclass says it is missing. Re-run after the fix: login 200 with the non-owner role, flag on, pool 5.
- Lesson: rehearse in Production mode with production-like settings, not only Development.
- Retry conditions (Ahmed's, plus Main 12:04): fresh backup branch, minimal outage window, rollback ready: restore the pooled owner POSTGRES_CONNECTION, set RLS_TENANT_CONTEXT off, run rls-rollback.sql if the policy was applied.
- Future releases with a migration need an owner connection for the migration step (a non-owner role cannot alter the schema).
