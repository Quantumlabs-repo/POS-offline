-- =====================================================================================================================
-- YourPOS — routines.sql: the canonical (and only) functions and triggers of schema pos
-- =====================================================================================================================
-- Purpose   Defines the three state-dependent rules that privileges cannot express (D10):
--             trg_cash_sessions_guard   on pos.cash_sessions  — a closed session is frozen; opening fields immutable
--             trg_expenses_void_once    on pos.expenses       — one void, nothing else ever changes
--             trg_users_owner_invariant on pos.users          — >= 1 active Owner whenever users is non-empty
--           It first DROPS EVERY non-internal trigger and EVERY function/procedure/aggregate in schema pos, then
--           re-creates exactly the canonical set, so a restored dump or manual change can never leave its own
--           routine behind (R14). Canonical function list: pos.cash_sessions_guard(), pos.expenses_void_once(),
--           pos.users_owner_invariant(). Nothing else may exist in pos.
-- Spec      DATABASE.md §5 and §13.2; SECURITY.md §9.3 (T16), BACKUP-RESTORE.md §6 step 7.
-- When      After EVERY migration-bundle run and after every restore / test restore, BEFORE grants.sql.
-- Runs as   yourpos_owner (never a superuser: the routines must be owned by yourpos_owner). Over Npgsql; no psql
--           meta-commands. Execute as ONE transaction (single Npgsql command / explicit transaction, or `psql -1`).
-- Idempotent   Drop-and-recreate; re-running yields the same catalog state.
--
-- Errors raised by the triggers (stable contract for Infrastructure's exception translation; the message always
-- starts with the prefix, followed by ': ' and an English technical explanation that must never reach end users):
--   SQLSTATE  message prefix                 raised when
--   YP001     cash_session_closed            UPDATE or DELETE of a cash session whose OLD.status = 'CLOSED'
--   YP002     cash_session_invalid_change    DELETE of an open session; status change other than OPEN->OPEN /
--                                            OPEN->CLOSED; change of id, opened_by_user_id, opened_at, opening_amount
--   YP003     expense_already_voided         UPDATE of an expense whose OLD.voided_at IS NOT NULL
--   YP004     expense_invalid_change         UPDATE of any expense column other than voided_at, voided_by_user_id,
--                                            void_reason
--   YP005     owner_invariant                at COMMIT (deferred): users is non-empty but no active user holds the
--                                            Owner role 01920000-0000-7000-8000-000000000001
-- Class YP is implementation-defined and unused by PostgreSQL, so these codes never collide with server errors.
-- =====================================================================================================================

DO $guard$
BEGIN
    IF current_user <> 'yourpos_owner' THEN
        RAISE EXCEPTION 'routines.sql must be executed as yourpos_owner (current_user = %)', current_user
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF to_regclass('pos.cash_sessions') IS NULL OR to_regclass('pos.expenses') IS NULL OR to_regclass('pos.users') IS NULL THEN
        RAISE EXCEPTION 'routines.sql: pos.cash_sessions, pos.expenses and pos.users must exist (run the migrations first)'
            USING ERRCODE = 'undefined_table';
    END IF;
END
$guard$;

-- ---------------------------------------------------------------------------------------------------------------------
-- 1. Drop every user-defined trigger in pos (FK/internal triggers are excluded), then every routine in pos that is not
--    an extension member. No CASCADE: if anything depends on a routine (a default, an index, a view) the script fails
--    instead of silently dropping schema objects.
-- ---------------------------------------------------------------------------------------------------------------------
DO $drop$
DECLARE
    r record;
BEGIN
    FOR r IN
        SELECT t.tgname, c.relname
        FROM pg_trigger t
        JOIN pg_class c ON c.oid = t.tgrelid
        WHERE c.relnamespace = 'pos'::regnamespace
          AND NOT t.tgisinternal
        ORDER BY c.relname, t.tgname
    LOOP
        EXECUTE format('DROP TRIGGER %I ON pos.%I', r.tgname, r.relname);
    END LOOP;

    FOR r IN
        SELECT p.oid::regprocedure AS signature, p.prokind
        FROM pg_proc p
        WHERE p.pronamespace = 'pos'::regnamespace
          AND NOT EXISTS (SELECT 1 FROM pg_depend d
                          WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
        ORDER BY p.oid
    LOOP
        EXECUTE format('DROP %s %s',
                       CASE r.prokind WHEN 'p' THEN 'PROCEDURE' WHEN 'a' THEN 'AGGREGATE' ELSE 'FUNCTION' END,
                       r.signature);
    END LOOP;
END
$drop$;

-- ---------------------------------------------------------------------------------------------------------------------
-- 2. trg_cash_sessions_guard — BEFORE UPDATE OR DELETE, FOR EACH ROW (DATABASE.md §3.9, §5, §8).
--    Note: SELECT ... FOR UPDATE does not fire it (no row change), so the D2 locking pattern is unaffected.
-- ---------------------------------------------------------------------------------------------------------------------
CREATE FUNCTION pos.cash_sessions_guard()
    RETURNS trigger
    LANGUAGE plpgsql
    SECURITY INVOKER
    SET search_path = pos
AS $fn$
BEGIN
    IF OLD.status = 'CLOSED' THEN
        RAISE EXCEPTION 'cash_session_closed: cash session % is closed and cannot be modified or deleted', OLD.id
            USING ERRCODE = 'YP001';
    END IF;

    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'cash_session_invalid_change: cash sessions are never deleted (session %)', OLD.id
            USING ERRCODE = 'YP002';
    END IF;

    IF NEW.status NOT IN ('OPEN', 'CLOSED') THEN
        RAISE EXCEPTION 'cash_session_invalid_change: status % is not a valid transition from OPEN (session %)',
                        NEW.status, OLD.id
            USING ERRCODE = 'YP002';
    END IF;

    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.opened_by_user_id IS DISTINCT FROM OLD.opened_by_user_id
       OR NEW.opened_at IS DISTINCT FROM OLD.opened_at
       OR NEW.opening_amount IS DISTINCT FROM OLD.opening_amount THEN
        RAISE EXCEPTION 'cash_session_invalid_change: id, opened_by_user_id, opened_at and opening_amount are immutable (session %)',
                        OLD.id
            USING ERRCODE = 'YP002';
    END IF;

    RETURN NEW;
END
$fn$;

CREATE TRIGGER trg_cash_sessions_guard
    BEFORE UPDATE OR DELETE ON pos.cash_sessions
    FOR EACH ROW EXECUTE FUNCTION pos.cash_sessions_guard();

-- ---------------------------------------------------------------------------------------------------------------------
-- 3. trg_expenses_void_once — BEFORE UPDATE, FOR EACH ROW (DATABASE.md §3.7, §5, D9).
--    The non-void comparison is over the whole row minus the three void columns, so a column added later is
--    immutable by default (fail closed).
-- ---------------------------------------------------------------------------------------------------------------------
CREATE FUNCTION pos.expenses_void_once()
    RETURNS trigger
    LANGUAGE plpgsql
    SECURITY INVOKER
    SET search_path = pos
AS $fn$
BEGIN
    IF OLD.voided_at IS NOT NULL THEN
        RAISE EXCEPTION 'expense_already_voided: expense % was voided at % and cannot change again', OLD.id, OLD.voided_at
            USING ERRCODE = 'YP003';
    END IF;

    IF (to_jsonb(NEW) - ARRAY['voided_at', 'voided_by_user_id', 'void_reason'])
       IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['voided_at', 'voided_by_user_id', 'void_reason']) THEN
        RAISE EXCEPTION 'expense_invalid_change: only voided_at, voided_by_user_id and void_reason may be updated (expense %)',
                        OLD.id
            USING ERRCODE = 'YP004';
    END IF;

    RETURN NEW;
END
$fn$;

CREATE TRIGGER trg_expenses_void_once
    BEFORE UPDATE ON pos.expenses
    FOR EACH ROW EXECUTE FUNCTION pos.expenses_void_once();

-- ---------------------------------------------------------------------------------------------------------------------
-- 4. trg_users_owner_invariant — deferred constraint trigger (DATABASE.md §3.8, §10, D10; SECURITY.md T16).
--    Checked at COMMIT, so a transaction may transiently demote one Owner while promoting another.
--    An empty users table is allowed (fresh install before First-Run Setup creates the Owner).
--    Concurrency: under READ COMMITTED two transactions demoting two different Owners could each still see the
--    other Owner active (write skew). The function therefore takes a transaction-scoped advisory lock first; every
--    following query gets a fresh snapshot, so the second committer sees the first one's change.
--    Advisory lock key: hashtextextended('users:owner_invariant', 0) — reserved; no other code may use it.
-- ---------------------------------------------------------------------------------------------------------------------
CREATE FUNCTION pos.users_owner_invariant()
    RETURNS trigger
    LANGUAGE plpgsql
    SECURITY INVOKER
    SET search_path = pos
AS $fn$
BEGIN
    PERFORM pg_advisory_xact_lock(hashtextextended('users:owner_invariant', 0));

    IF EXISTS (SELECT 1 FROM pos.users)
       AND NOT EXISTS (SELECT 1
                       FROM pos.users u
                       WHERE u.is_active
                         AND u.role_id = '01920000-0000-7000-8000-000000000001'::uuid) THEN
        RAISE EXCEPTION 'owner_invariant: at least one active user with the Owner role must exist'
            USING ERRCODE = 'YP005';
    END IF;

    RETURN NULL;
END
$fn$;

CREATE CONSTRAINT TRIGGER trg_users_owner_invariant
    AFTER INSERT OR UPDATE OF role_id, is_active OR DELETE ON pos.users
    DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION pos.users_owner_invariant();

-- EXECUTE on these functions is revoked from PUBLIC by grants.sql, which always runs next.
