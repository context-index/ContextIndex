-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
-- SPDX-FileCopyrightText: 2026 Husam Ebish
-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
-- ContextIndex: move one database of an EXISTING PostgreSQL volume from the superuser to the application role
-- (docs/UPGRADING.md, "PostgreSQL in Docker: dedicated application role"). New volumes do not need this: their init script
-- (initdb/10-contextindex.sh) creates the application role before ContextIndex creates anything.
--
-- Run it as the superuser in the management database and in every project database (ci_*), with
--   -v new_owner=<application role>                    the role ContextIndex connects with from now on (LOGIN CREATEDB)
--   -v runtime_user=<runtime role>                     optional: the runtime role of the saved PostgreSQL connection, if one is used
-- The superuser of volumes created before this change is the bootstrap superuser: PostgreSQL cannot take SUPERUSER from it, and
-- REASSIGN OWNED refuses it, so this script transfers the objects ContextIndex created one by one (the database, tables, views,
-- sequences that no column owns, functions, types and schemas; not the objects of extensions such as pgvector).
\set ON_ERROR_STOP on
SELECT set_config('contextindex.new_owner', :'new_owner', false);

DO $$
DECLARE
    new_owner text := current_setting('contextindex.new_owner');
    old_owner oid := (SELECT datdba FROM pg_database WHERE datname = current_database());
    item record;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = new_owner AND (rolcreatedb OR rolsuper)) THEN
        RAISE EXCEPTION 'role % does not exist or has no CREATEDB', new_owner;
    END IF;
    IF (SELECT rolsuper FROM pg_roles WHERE rolname = new_owner) THEN
        RAISE EXCEPTION 'role % is a superuser; the application role must not be one', new_owner;
    END IF;
    FOR item IN
        -- Relations (indexes and the sequences of identity/serial columns follow their table).
        SELECT format('ALTER %s %s OWNER TO %I',
                      CASE c.relkind WHEN 'S' THEN 'SEQUENCE' WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW'
                                     WHEN 'f' THEN 'FOREIGN TABLE' ELSE 'TABLE' END,
                      c.oid::regclass, new_owner) AS statement
        FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relowner = old_owner AND c.relkind IN ('r', 'p', 'v', 'm', 'f', 'S')
          AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_toast%'
          AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid
                          AND (d.deptype = 'e' OR (c.relkind = 'S' AND d.deptype IN ('a', 'i'))))
        UNION ALL
        SELECT format('ALTER ROUTINE %s OWNER TO %I', p.oid::regprocedure, new_owner)
        FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE p.proowner = old_owner AND n.nspname NOT IN ('pg_catalog', 'information_schema')
          AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
        UNION ALL
        SELECT format('ALTER TYPE %s OWNER TO %I', t.oid::regtype, new_owner)
        FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
        WHERE t.typowner = old_owner AND t.typtype IN ('c', 'd', 'e', 'r') AND n.nspname NOT IN ('pg_catalog', 'information_schema')
          AND (t.typrelid = 0 OR (SELECT relkind FROM pg_class WHERE oid = t.typrelid) = 'c')
          AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_type'::regclass AND d.objid = t.oid AND d.deptype = 'e')
        UNION ALL
        SELECT format('ALTER SCHEMA %I OWNER TO %I', n.nspname, new_owner)
        FROM pg_namespace n
        WHERE n.nspowner = old_owner AND n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg\_%'
          AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_namespace'::regclass AND d.objid = n.oid AND d.deptype = 'e')
    LOOP
        EXECUTE item.statement;
    END LOOP;
    EXECUTE format('ALTER DATABASE %I OWNER TO %I', current_database(), new_owner);
END $$;

-- With a runtime role: tables and sequences the application role creates from now on are granted to it, as the provisioning does.
\if :{?runtime_user}
ALTER DEFAULT PRIVILEGES FOR ROLE :"new_owner" IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"runtime_user";
ALTER DEFAULT PRIVILEGES FOR ROLE :"new_owner" IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO :"runtime_user";
\endif
SELECT current_database() AS database, pg_get_userbyid(datdba) AS owner FROM pg_database WHERE datname = current_database();
