-- So a registered day can be undone, a fodring row keeps the deaths it took out and the history row it made.
-- dambrug.fodringer_pr_dag: how many times a day the ponds are fed, for the feeding sheet's "per feeding" column.
-- Applied to the shared Neon database on 2026-12-17.

BEGIN;

ALTER TABLE fodring ADD COLUMN doede_stk integer NOT NULL DEFAULT 0 CHECK (doede_stk >= 0);
ALTER TABLE fodring ADD COLUMN doede_kg numeric(14, 3) NOT NULL DEFAULT 0 CHECK (doede_kg >= 0);
ALTER TABLE fodring ADD COLUMN haendelse_id integer REFERENCES haendelse (id) ON DELETE SET NULL;

ALTER TABLE dambrug ADD COLUMN fodringer_pr_dag smallint NOT NULL DEFAULT 1
    CONSTRAINT dambrug_fodringer_pr_dag_check CHECK (fodringer_pr_dag BETWEEN 1 AND 12);

COMMIT;
