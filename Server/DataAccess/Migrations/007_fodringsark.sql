-- How often a new feeding sheet (fodringsark) is made for the dambrug, in days.
-- The sheet covers that many days, starting the day it is made.
-- Applied to the shared Neon database on 2026-12-15.

BEGIN;

ALTER TABLE dambrug ADD COLUMN fodringsark_dage smallint NOT NULL DEFAULT 7
    CONSTRAINT dambrug_fodringsark_dage_check CHECK (fodringsark_dage BETWEEN 1 AND 31);

COMMIT;
