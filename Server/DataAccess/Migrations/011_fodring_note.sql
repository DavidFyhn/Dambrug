-- The note from registering a day is kept on the fodring row, so it is also saved for ponds without dead fish.
-- Until now it was only saved on the haendelse row for the deaths; those notes are copied here.
-- Applied to the shared Neon database on 2026-12-21.

BEGIN;

ALTER TABLE fodring ADD COLUMN note text;

UPDATE fodring f SET note = h.note FROM haendelse h WHERE h.id = f.haendelse_id AND h.note IS NOT NULL;

COMMIT;
