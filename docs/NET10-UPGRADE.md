# .NET 8 to .NET 10 upgrade notes (NEW-10, Sprint S9)

Branch `net10-upgrade`. Status: built and gated locally; not on production.

What changed: every project targets net10.0; Dockerfile uses the 10.0 SDK and ASP.NET images; CI uses dotnet-version 10.0.x; EF Core Design and Sqlite 10.0.15, Npgsql EF Core 10.0.4 (pinned, no wildcards). No new migration was generated and no warning class is silenced (no NoWarn or TreatWarningsAsErrors anywhere). Test packages were left as they were because they run on net10.0.

Rollback (AC6): redeploy the previous commit (the net8.0 image) from the Render dashboard (Manual Deploy > Deploy a specific commit, the last net8 commit before the merge). The database is not changed by the upgrade, so no data rollback is needed. For production, take a fresh backup first (see the production migration owner step; production RLS role ph_app_rls and RLS_TENANT_CONTEXT=on are unchanged).

Production deploy waits for the owner's go-ahead.
