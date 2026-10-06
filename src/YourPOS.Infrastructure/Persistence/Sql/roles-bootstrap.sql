-- =====================================================================================================================
-- YourPOS — roles-bootstrap.sql: cluster roles (DEVELOPMENT / TEST ONLY)
-- =====================================================================================================================
-- !! Never used on customer machines. The Windows installer (Phase 18, DEPLOYMENT.md §5.4) provisions roles itself;
-- !! this file mirrors what it must do so privilege bugs surface in development (DATABASE.md §13, §15).
--
-- Purpose   Creates or re-asserts the three YourPOS login roles with exactly the DATABASE.md §13 attributes:
--             yourpos_owner   LOGIN NOSUPERUSER CREATEDB NOCREATEROLE, member of pg_signal_backend
--             yourpos_app     LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT CONNECTION LIMIT 10,
--                             search_path = pos
--             yourpos_backup  LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE, member of pg_read_all_data
--           and (re)sets their passwords. Idempotent: re-running re-asserts attributes, memberships and passwords.
--
-- Bootstrap sequence (who runs what):
--   1. SUPERUSER (postgres), any database:   roles-bootstrap.sql            (this file)
--   2. SUPERUSER, any database:              CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0
--                                            ENCODING 'UTF8' LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8'
--                                            LC_COLLATE 'C.UTF-8' LC_CTYPE 'C.UTF-8'   -- only if missing; cannot run
--                                            inside a transaction or a DO block, so the runner issues it. Builtin
--                                            C.UTF-8 is owner ruling D16 (OS-independent ordering and case mapping).
--                                            LC_CTYPE must not be C/POSIX: pg_trgm classifies letters through it and
--                                            would see no Arabic word characters. database-bootstrap.sql verifies both.
--   3. SUPERUSER, connected to yourpos:      database-bootstrap.sql   (database + schemas pos, ext -> yourpos_owner)
--   4. yourpos_owner, connected to yourpos:  EF Core migrations (they create pg_trgm in ext)
--   5. yourpos_owner, connected to yourpos:  routines.sql, then grants.sql
--
-- Password input (never literal in this file, never on a command line):
--   Before executing this file, in the SAME session/transaction, the runner sets three custom settings with a BOUND
--   parameter, e.g. Npgsql:
--       SELECT set_config('yourpos.bootstrap_owner_password',  @owner,  true);
--       SELECT set_config('yourpos.bootstrap_app_password',    @app,    true);
--       SELECT set_config('yourpos.bootstrap_backup_password', @backup, true);
--   or psql (>= 16):  SELECT set_config('yourpos.bootstrap_owner_password', $1, true) \bind :owner_pw \g
--   Use is_local = true inside one transaction (psql -1 / an Npgsql transaction) so they vanish at commit; this file
--   also clears them. The runner should first run, as superuser,
--       SET log_statement = 'none'; SET log_min_error_statement = 'panic'; SET log_error_verbosity = 'terse';
--   so neither the bound values nor the dynamic ALTER ROLE text can reach the server log on any error. This file
--   repeats those settings for its own statements. Passwords must be non-empty (fail closed).
-- =====================================================================================================================

SET log_statement = 'none';
SET log_min_error_statement = 'panic';
SET log_error_verbosity = 'terse';

DO $roles$
DECLARE
    owner_password  text := nullif(current_setting('yourpos.bootstrap_owner_password', true), '');
    app_password    text := nullif(current_setting('yourpos.bootstrap_app_password', true), '');
    backup_password text := nullif(current_setting('yourpos.bootstrap_backup_password', true), '');
BEGIN
    IF NOT (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) THEN
        RAISE EXCEPTION 'roles-bootstrap.sql must be executed by a superuser (current_user = %)', current_user
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    IF owner_password IS NULL OR app_password IS NULL OR backup_password IS NULL THEN
        RAISE EXCEPTION 'roles-bootstrap.sql: settings yourpos.bootstrap_owner_password, yourpos.bootstrap_app_password and yourpos.bootstrap_backup_password must be set (non-empty) before running'
            USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- yourpos_owner: migrations, routines/grants, restore. CREATEDB for restore-to-new-database and test restores.
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'yourpos_owner') THEN
        CREATE ROLE yourpos_owner;
    END IF;
    EXECUTE format('ALTER ROLE yourpos_owner WITH LOGIN NOSUPERUSER CREATEDB NOCREATEROLE INHERIT NOREPLICATION NOBYPASSRLS CONNECTION LIMIT -1 PASSWORD %L',
                   owner_password);
    GRANT pg_signal_backend TO yourpos_owner;

    -- yourpos_app: the running POS, least-privilege DML. NOINHERIT: it never acts through any role membership.
    -- CONNECTION LIMIT 10 is coupled to DatabaseOptions.ApplicationRoleConnectionLimit: the app's MaxPoolSize (default 8)
    -- is validated to stay strictly below it, leaving room for the headless scheduled-backup process. Change both together.
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'yourpos_app') THEN
        CREATE ROLE yourpos_app;
    END IF;
    EXECUTE format('ALTER ROLE yourpos_app WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS CONNECTION LIMIT 10 PASSWORD %L',
                   app_password);
    ALTER ROLE yourpos_app SET search_path = pos;

    -- yourpos_backup: pg_dump only, read-only through pg_read_all_data (needs INHERIT to use the membership).
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'yourpos_backup') THEN
        CREATE ROLE yourpos_backup;
    END IF;
    EXECUTE format('ALTER ROLE yourpos_backup WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT NOREPLICATION NOBYPASSRLS CONNECTION LIMIT -1 PASSWORD %L',
                   backup_password);
    GRANT pg_read_all_data TO yourpos_backup;

    -- Clear at session level (is_local = false) so a session-level value set by the runner does not survive either.
    PERFORM set_config('yourpos.bootstrap_owner_password', '', false),
            set_config('yourpos.bootstrap_app_password', '', false),
            set_config('yourpos.bootstrap_backup_password', '', false);
END
$roles$;

RESET log_statement;
RESET log_min_error_statement;
RESET log_error_verbosity;
