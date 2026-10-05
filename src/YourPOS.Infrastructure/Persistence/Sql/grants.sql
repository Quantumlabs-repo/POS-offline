-- =====================================================================================================================
-- YourPOS — grants.sql: canonical privilege model of the yourpos_app / yourpos_backup roles (per database)
-- =====================================================================================================================
-- Purpose   The single, versioned source of every database-, schema-, table-, column- and sequence-level privilege
--           and of the fail-closed default privileges. Migrations issue no grants (DATABASE.md §12).
-- Spec      DATABASE.md §5 (immutability matrix) and §13 / §13.1 (steps 1–5); SECURITY.md §9.3.
--           The PR that adds a table adds its row to the matrix below AND to DATABASE.md §5; the privilege-drift
--           integration test asserts this file's result equals the §5 matrix.
-- When      After EVERY migration-bundle run (install, upgrade, repair, --maintenance upgrade-db, dev bootstrap,
--           integration-test fixture) and after every restore / test restore BEFORE the swap — always AFTER
--           routines.sql (BACKUP-RESTORE.md §6 step 7, DEPLOYMENT.md §5.5).
-- Runs as   yourpos_owner (never a superuser), connected to the target database. It uses current_database(), so the
--           same file serves `yourpos` and the `yourpos_restore_<ts>` / `yourpos_verify_<ts>` scratch databases.
--           Executed by Infrastructure over Npgsql (no psql on customer machines); contains no psql meta-commands.
-- Transaction  Execute as ONE transaction (a single Npgsql command / explicit transaction, or `psql -1`). The file
--           itself contains no BEGIN/COMMIT so a caller-owned transaction is respected.
-- Idempotent   Every statement is a REVOKE/GRANT; the matrix is first revoked, then re-granted. Re-running is harmless.
-- Fails     - when not run as yourpos_owner;
--           - when a table listed in the matrix does not exist (the schema and this file are out of step).
--           A table that exists in schema pos but is NOT in the matrix keeps SELECT only (fail closed) and raises a
--           WARNING; CI's privilege-drift test turns that into a failure.
-- =====================================================================================================================

DO $guard$
BEGIN
    IF current_user <> 'yourpos_owner' THEN
        RAISE EXCEPTION 'grants.sql must be executed as yourpos_owner (current_user = %)', current_user
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF to_regnamespace('pos') IS NULL OR to_regnamespace('ext') IS NULL THEN
        RAISE EXCEPTION 'grants.sql: schemas pos and ext must exist (run the migrations first)'
            USING ERRCODE = 'invalid_schema_name';
    END IF;
END
$guard$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Step 1 — database: nobody but the two runtime roles may connect; no TEMP/CREATE for anyone but the owner.
-- ---------------------------------------------------------------------------------------------------------------------
DO $step1$
BEGIN
    EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC, yourpos_app, yourpos_backup', current_database());
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO yourpos_app, yourpos_backup', current_database());
END
$step1$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Step 2 — schemas: USAGE on pos and ext for the app, never CREATE. public is closed (it may have been dropped).
-- yourpos_backup reads through pg_read_all_data (which includes schema USAGE) and needs nothing here.
-- ---------------------------------------------------------------------------------------------------------------------
DO $step2$
BEGIN
    IF to_regnamespace('public') IS NOT NULL THEN
        REVOKE ALL ON SCHEMA public FROM PUBLIC, yourpos_app, yourpos_backup;
    END IF;
END
$step2$;

REVOKE ALL ON SCHEMA pos, ext FROM PUBLIC, yourpos_app, yourpos_backup;
GRANT USAGE ON SCHEMA pos, ext TO yourpos_app;

-- ---------------------------------------------------------------------------------------------------------------------
-- Step 3 — tables: revoke everything (table-level REVOKE also removes column-level privileges), then apply the
-- DATABASE.md §5 matrix. Never TRUNCATE, REFERENCES or TRIGGER for the app role.
-- ---------------------------------------------------------------------------------------------------------------------
REVOKE ALL ON ALL TABLES IN SCHEMA pos FROM PUBLIC, yourpos_app, yourpos_backup;

DO $step3$
DECLARE
    m record;
    t record;
BEGIN
    CREATE TEMP TABLE IF NOT EXISTS pg_temp.yourpos_grant_matrix (
        table_name     text PRIMARY KEY,
        privileges     text NOT NULL,          -- table-level privileges for yourpos_app
        update_columns text[]                  -- column-level UPDATE, if any
    ) ON COMMIT DROP;
    TRUNCATE pg_temp.yourpos_grant_matrix;

    INSERT INTO pg_temp.yourpos_grant_matrix (table_name, privileges, update_columns) VALUES
        -- Append-only history: insert-only (§5 rows 1–4).
        ('sales',                       'SELECT, INSERT',         NULL),
        ('sale_items',                  'SELECT, INSERT',         NULL),
        ('payments',                    'SELECT, INSERT',         NULL),
        ('returns',                     'SELECT, INSERT',         NULL),
        ('return_items',                'SELECT, INSERT',         NULL),
        ('purchases',                   'SELECT, INSERT',         NULL),
        ('purchase_items',              'SELECT, INSERT',         NULL),
        ('stock_movements',             'SELECT, INSERT',         NULL),
        ('cash_movements',              'SELECT, INSERT',         NULL),
        ('audit_logs',                  'SELECT, INSERT',         NULL),
        -- Insert plus a one-time void (column-level UPDATE; trg_expenses_void_once in routines.sql).
        ('expenses',                    'SELECT, INSERT',         ARRAY['voided_at', 'voided_by_user_id', 'void_reason']),
        -- Gapless counters: only next_number moves; no INSERT/DELETE (§6, U2).
        ('document_counters',           'SELECT',                 ARRAY['next_number']),
        -- Configuration / transient state: full DML.
        ('barcodes',                    'SELECT, INSERT, UPDATE, DELETE', NULL),
        ('role_permissions',            'SELECT, INSERT, UPDATE, DELETE', NULL),
        ('checkout_drafts',             'SELECT, INSERT, UPDATE, DELETE', NULL),
        -- Migration- or restore-owned: read-only.
        ('permissions',                 'SELECT',                 NULL),
        ('document_number_retirements', 'SELECT',                 NULL),
        ('__EFMigrationsHistory',       'SELECT',                 NULL),
        -- Mutable master / config data, never deleted (incl. cash_sessions guarded by trg_cash_sessions_guard and
        -- users guarded by trg_users_owner_invariant).
        ('categories',                  'SELECT, INSERT, UPDATE', NULL),
        ('products',                    'SELECT, INSERT, UPDATE', NULL),
        ('inventory_items',             'SELECT, INSERT, UPDATE', NULL),
        ('customers',                   'SELECT, INSERT, UPDATE', NULL),
        ('suppliers',                   'SELECT, INSERT, UPDATE', NULL),
        ('expense_categories',          'SELECT, INSERT, UPDATE', NULL),
        ('users',                       'SELECT, INSERT, UPDATE', NULL),
        ('owner_recovery',              'SELECT, INSERT, UPDATE', NULL),
        ('roles',                       'SELECT, INSERT, UPDATE', NULL),
        ('cash_sessions',               'SELECT, INSERT, UPDATE', NULL),
        ('application_settings',        'SELECT, INSERT, UPDATE', NULL),
        ('license_information',         'SELECT, INSERT, UPDATE', NULL);

    -- A listed table that does not exist means the schema and this file are out of step: fail loudly.
    FOR m IN
        SELECT g.table_name
        FROM pg_temp.yourpos_grant_matrix g
        WHERE to_regclass(format('pos.%I', g.table_name)) IS NULL
        ORDER BY g.table_name
    LOOP
        RAISE EXCEPTION 'grants.sql: table pos.% is in the privilege matrix but does not exist', m.table_name
            USING ERRCODE = 'undefined_table';
    END LOOP;

    FOR m IN SELECT * FROM pg_temp.yourpos_grant_matrix ORDER BY table_name LOOP
        EXECUTE format('GRANT %s ON TABLE pos.%I TO yourpos_app', m.privileges, m.table_name);
        IF m.update_columns IS NOT NULL THEN
            EXECUTE format('GRANT UPDATE (%s) ON TABLE pos.%I TO yourpos_app',
                           (SELECT string_agg(quote_ident(c), ', ') FROM unnest(m.update_columns) AS c),
                           m.table_name);
        END IF;
    END LOOP;

    -- Unclassified tables / views: SELECT only (the fail-closed default of step 5), and a warning.
    FOR t IN
        SELECT c.relname
        FROM pg_class c
        WHERE c.relnamespace = 'pos'::regnamespace
          AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
          AND c.relname NOT IN (SELECT table_name FROM pg_temp.yourpos_grant_matrix)
        ORDER BY c.relname
    LOOP
        EXECUTE format('GRANT SELECT ON TABLE pos.%I TO yourpos_app', t.relname);
        RAISE WARNING 'grants.sql: pos.% is not classified in the privilege matrix; yourpos_app gets SELECT only', t.relname;
    END LOOP;

    DROP TABLE pg_temp.yourpos_grant_matrix;
END
$step3$;

-- Trigger functions are never called directly; nobody but the owner needs EXECUTE on routines in pos.
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA pos FROM PUBLIC, yourpos_app, yourpos_backup;

-- ---------------------------------------------------------------------------------------------------------------------
-- Step 4 — sequences (identity sequences only in V1, e.g. stock_movements.seq).
-- ---------------------------------------------------------------------------------------------------------------------
REVOKE ALL ON ALL SEQUENCES IN SCHEMA pos FROM PUBLIC, yourpos_app, yourpos_backup;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA pos TO yourpos_app;

-- ---------------------------------------------------------------------------------------------------------------------
-- Step 5 — fail-closed default privileges (per database, so scratch databases get them too): a table created later
-- by yourpos_owner in pos is readable by the app, never writable, until this file grants writes explicitly.
-- Any broader default (global or per schema) left by earlier tooling is removed first.
-- ---------------------------------------------------------------------------------------------------------------------
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner REVOKE ALL ON TABLES FROM yourpos_app, yourpos_backup;
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner REVOKE ALL ON SEQUENCES FROM yourpos_app, yourpos_backup;
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos REVOKE ALL ON TABLES FROM yourpos_app, yourpos_backup;
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos REVOKE ALL ON SEQUENCES FROM yourpos_app, yourpos_backup;
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos GRANT SELECT ON TABLES TO yourpos_app;
ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos GRANT USAGE, SELECT ON SEQUENCES TO yourpos_app;
