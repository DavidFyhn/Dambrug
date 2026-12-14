-- New event types for fish leaving a pond (død, salg, fejlberegning) and moving between ponds
-- (flyt_ud on the pond the fish leave, flyt_ind on the pond they go to).
-- modpart_dam_id is the other pond in a move.
-- Applied to the shared Neon database on 2026-12-14.

BEGIN;

ALTER TABLE haendelse DROP CONSTRAINT haendelse_type_check;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_type_check CHECK (type IN (
    'indkoeb', 'klaekning',
    'doed', 'salg', 'fejlberegning',
    'flyt_ud', 'flyt_ind'
));

ALTER TABLE haendelse ADD COLUMN modpart_dam_id integer REFERENCES damme (id) ON DELETE SET NULL;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_modpart_check
    CHECK ((type IN ('flyt_ud', 'flyt_ind')) = (modpart_dam_id IS NOT NULL) OR modpart_dam_id IS NULL);

COMMIT;
