-- Sample weighing (prøvevejning): a number of fish are weighed, and the pond's biomass is set to
-- fish count × the sample's average weight.
-- For a proevevejning, antal_stk/biomasse_kg are the sample, so gns_vaegt_gr is the measured
-- average weight; fra_antal_stk/fra_biomasse_kg are the pond's numbers just before the weighing.
-- Applied to the shared Neon database on 2026-12-15.

BEGIN;

ALTER TABLE haendelse DROP CONSTRAINT haendelse_type_check;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_type_check CHECK (type IN (
    'indkoeb', 'klaekning',
    'doed', 'salg', 'fejlberegning',
    'flyt_ud', 'flyt_ind',
    'rettelse',
    'proevevejning'
));

ALTER TABLE haendelse DROP CONSTRAINT haendelse_maengde_check;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_maengde_check CHECK (
    CASE type
        WHEN 'rettelse' THEN
            fra_antal_stk IS NOT NULL AND fra_biomasse_kg IS NOT NULL
            AND antal_stk >= 0 AND biomasse_kg >= 0
            AND fra_antal_stk >= 0 AND fra_biomasse_kg >= 0
            AND (antal_stk > 0 OR biomasse_kg = 0)
        WHEN 'proevevejning' THEN
            fra_antal_stk IS NOT NULL AND fra_biomasse_kg IS NOT NULL
            AND antal_stk > 0 AND biomasse_kg > 0
            AND antal_stk <= fra_antal_stk AND fra_biomasse_kg >= 0
        ELSE
            antal_stk > 0 AND biomasse_kg > 0
            AND fra_antal_stk IS NULL AND fra_biomasse_kg IS NULL
    END);

COMMIT;
