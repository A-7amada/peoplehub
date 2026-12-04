# .NET 8 to .NET 10 upgrade notes (NEW-10, Sprint S9)

Branch `net10-upgrade`. Status: built and gated locally; not on production.

What changed: every project targets net10.0; Dockerfile uses the 10.0 SDK and ASP.NET images; CI uses dotnet-version 10.0.x; EF Core Design and Sqlite 10.0.15, Npgsql EF Core 10.0.4 (pinned, no wildcards). No new migration was generated and no warning class is silenced (no NoWarn or TreatWarningsAsErrors anywhere). Test packages were left as they were because they run on net10.0.

Rollback (AC6): redeploy the previous commit (the net8.0 image) from the Render dashboard (Manual Deploy > Deploy a specific commit, the last net8 commit before the merge). The database is not changed by the upgrade, so no data rollback is needed. For production, take a fresh backup first (see the production migration owner step; production RLS role ph_app_rls and RLS_TENANT_CONTEXT=on are unchanged).

Production deploy waits for the owner's go-ahead.

## Production finding 2026-12-04 and fix (TC-NEW-10-8)
First production deploy of 738b3de failed at startup: exit 139, Postgres 42501 "permission denied for schema public" at Program.cs MigrateAsync. EF Core 10 runs CREATE TABLE IF NOT EXISTS on the history table every start, and the production app role ph_app_rls has no CREATE on the schema (least privilege, kept). Render kept the previous build live; no downtime. Fix: startup calls MigrateAsync only when GetPendingMigrationsAsync is non-empty (read-only check). When a migration is pending the owner step is still required, as before. No privilege change. Rehearsal as the non-owner role on a Neon scratch branch of the pre-deploy backup is recorded below once run.

Rehearsal 2026-12-04 18:28 (before redeploying to production): Neon scratch branch of production (78 migrations), app built from this fix run locally in Production mode as the non-owner ph_app_rls on the direct host with RLS_TENANT_CONTEXT=on and a key=value connection string. Startup completed with no 42501 and no migration attempt, /health/ready 200, onboarding smoke steps 1 to 10 PASS (step 11, cleanup, ran past the local time limit; the run had zero permission errors in the log). The scratch branch auto-deletes on 2026-12-05 18:27.
