-- =====================================================================================================================
-- YourPOS — database-bootstrap.sql: database and schema ownership (DEVELOPMENT / TEST ONLY)
-- =====================================================================================================================
-- !! Never used on customer machines; the installer (Phase 18, DEPLOYMENT.md §5.4) mirrors it.
--
-- Purpose   Step 3 of the bootstrap sequence documented in roles-bootstrap.sql: makes yourpos_owner the owner of the
--           CURRENT database and creates schemas pos and ext owned by yourpos_owner (DATABASE.md §2.1, §13).
--           pg_trgm is NOT created here: the initial EF migration creates it in ext as yourpos_owner (trusted
--           extension), so the migration must use IF NOT EXISTS semantics for both schemas and the extension.
-- Runs as   a SUPERUSER, connected to the target database (yourpos, or a test database), AFTER roles-bootstrap.sql
--           and after the database exists. No psql meta-commands; run as one transaction.
-- Idempotent   CREATE ... IF NOT EXISTS plus unconditional ALTER ... OWNER.
-- =====================================================================================================================

DO $db$
BEGIN
    IF NOT (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) THEN
        RAISE EXCEPTION 'database-bootstrap.sql must be executed by a superuser (current_user = %)', current_user
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'yourpos_owner') THEN
        RAISE EXCEPTION 'database-bootstrap.sql: role yourpos_owner does not exist (run roles-bootstrap.sql first)'
            USING ERRCODE = 'undefined_object';
    END IF;
    IF (SELECT pg_encoding_to_char(encoding) FROM pg_database WHERE datname = current_database()) <> 'UTF8' THEN
        RAISE EXCEPTION 'database-bootstrap.sql: database % must use UTF8 encoding', current_database()
            USING ERRCODE = 'invalid_parameter_value';
    END IF;
    -- Owner ruling D16: the builtin locale provider with C.UTF-8, and a UTF-8 libc LC_CTYPE (pg_trgm classifies letters
    -- through it; C/POSIX hides every Arabic letter). See roles-bootstrap.sql step 2. The locale of an existing
    -- database cannot be changed in place; drop and re-create it (development data only).
    IF NOT EXISTS (SELECT 1 FROM pg_database
                   WHERE datname = current_database() AND datlocprovider = 'b' AND datlocale = 'C.UTF-8'
                     AND datctype NOT IN ('C', 'POSIX')) THEN
        RAISE EXCEPTION 'database-bootstrap.sql: database % must use LOCALE_PROVIDER builtin BUILTIN_LOCALE ''C.UTF-8'' with a UTF-8 LC_CTYPE (not C/POSIX)', current_database()
            USING ERRCODE = 'invalid_parameter_value';
    END IF;

    EXECUTE format('ALTER DATABASE %I OWNER TO yourpos_owner', current_database());
END
$db$;

CREATE SCHEMA IF NOT EXISTS pos AUTHORIZATION yourpos_owner;
ALTER SCHEMA pos OWNER TO yourpos_owner;

CREATE SCHEMA IF NOT EXISTS ext AUTHORIZATION yourpos_owner;
ALTER SCHEMA ext OWNER TO yourpos_owner;
