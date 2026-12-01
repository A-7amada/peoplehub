# Staging (ADR-0019)

Free, manual deploy only. Same repo, same code path as production.

## State (2026-12-01: live)

- Neon branch `staging` in project `peoplehub-demo` (branch id `br-tiny-mud-bci7x05e`, parent `production`, data and schema copied, auto-delete: Never). Shared 100 CU-hours; the compute scales to zero when idle.
- Render service `peoplehub-staging` (id `srv-dc7f465g1s2s73bd9ffg`): **created, Live**, Free instance, Frankfurt, Docker, branch `main`, auto-deploy **Off** (Settings > Build & Deploy > Auto-Deploy = Off). URL: https://peoplehub-staging.onrender.com
- First Live deploy on Postgres: `dep-dc7fhgom7kps73e791k0` (commit `b90c7af`). Smoke passed: `/health/ready` returns ready, sign-in works (demo account), migrations applied at boot.

## Environment

Same variables as production, with staging-specific values: `POSTGRES_CONNECTION` = the staging branch string, `HR_SEED_PASSWORD` = staging-only value, `PLATFORM_ADMIN_EMAIL`/`PLATFORM_ADMIN_PASSWORD` = staging-only values. Email stays off everywhere.

**Connection string form matters:** Npgsql in this app parses `POSTGRES_CONNECTION` as key=value. The URI form that Neon's Connect dialog copies (`postgresql://user:pass@host/db?sslmode=...`) fails at boot with `KeyNotFoundException` in `NpgsqlConnectionStringBuilder` (deploy exit 139, migration retry loop). Always save it in key=value form: `Host=...;Port=5432;Username=...;Password=...;Database=neondb;Ssl Mode=Require`.

## Deviation from production parity

The staging branch predates the RLS rollout, so it has no `ph_app_rls` role and no row-level-security policies. Staging connects as `neondb_owner` with `RLS_TENANT_CONTEXT` unset (off); production connects as `ph_app_rls` on the direct host with `RLS_TENANT_CONTEXT=on` (116 policies). Owner roles bypass RLS by design, so staging exercises the same code paths but not the RLS enforcement layer. Restoring parity means creating `ph_app_rls` on the branch and applying `docs/architecture/rls/postgres-rls.sql` via the Neon SQL editor — deferred; flagged as a known deviation.

## Release flow

1. Push to `main`, wait for CI green on the exact SHA.
2. Deploy staging first (Render dashboard, Manual Deploy > Deploy latest commit). Migrations run there first; smoke `/health/ready` and a sign-in.
3. Deploy production (manual). Rollback = Manual Deploy > select a previous successful deploy (redeploy that specific commit).

## Cost

All free tier. If Render or Neon asks for a card or an upgrade at any step, stop: that is a spend decision.
