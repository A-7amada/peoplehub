-- Rollback for postgres-rls.sql. Safe to run any time, any number of times. Restores the state before RLS (the app still filters by TenantId itself).
DO $$
DECLARE r record;
BEGIN
  FOR r IN SELECT schemaname, tablename FROM pg_policies WHERE policyname = 'tenant_isolation' AND schemaname = 'public'
  LOOP
    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I.%I', r.schemaname, r.tablename);
    EXECUTE format('ALTER TABLE %I.%I NO FORCE ROW LEVEL SECURITY', r.schemaname, r.tablename);
    EXECUTE format('ALTER TABLE %I.%I DISABLE ROW LEVEL SECURITY', r.schemaname, r.tablename);
  END LOOP;
END $$;
-- Check: SELECT count(*) FROM pg_policies WHERE policyname = 'tenant_isolation';  -- must be 0
-- Check: SELECT count(*) FROM pg_class WHERE relrowsecurity AND relnamespace = 'public'::regnamespace; -- must be 0
