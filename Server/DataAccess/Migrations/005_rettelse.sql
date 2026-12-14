-- Manual corrections of a pond's fish count or biomass (from "Rediger" or a new pond with fish)
-- are recorded in the history as type 'rettelse'.
-- For a rettelse, fra_antal_stk/fra_biomasse_kg are the numbers before and antal_stk/biomasse_kg
-- the numbers after the correction; both may be 0. Other types keep their positive amounts.
-- Applied to the shared Neon database on 2026-12-14.

BEGIN;

ALTER TABLE haendelse DROP CONSTRAINT haendelse_type_check;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_type_check CHECK (type IN (
    'indkoeb', 'klaekning',
    'doed', 'salg', 'fejlberegning',
    'flyt_ud', 'flyt_ind',
    'rettelse'
));

ALTER TABLE haendelse ADD COLUMN fra_antal_stk integer;
ALTER TABLE haendelse ADD COLUMN fra_biomasse_kg numeric(14, 3);

ALTER TABLE haendelse DROP CONSTRAINT haendelse_antal_stk_check;
ALTER TABLE haendelse DROP CONSTRAINT haendelse_biomasse_kg_check;
ALTER TABLE haendelse ADD CONSTRAINT haendelse_maengde_check CHECK (
    CASE WHEN type = 'rettelse'
        THEN fra_antal_stk IS NOT NULL AND fra_biomasse_kg IS NOT NULL
             AND antal_stk >= 0 AND biomasse_kg >= 0
             AND fra_antal_stk >= 0 AND fra_biomasse_kg >= 0
             AND (antal_stk > 0 OR biomasse_kg = 0)
        ELSE antal_stk > 0 AND biomasse_kg > 0
             AND fra_antal_stk IS NULL AND fra_biomasse_kg IS NULL
    END);

-- A correction can empty the pond, so the average weight must not divide by zero.
ALTER TABLE haendelse DROP COLUMN gns_vaegt_gr;
ALTER TABLE haendelse ADD COLUMN gns_vaegt_gr numeric
    GENERATED ALWAYS AS (biomasse_kg * 1000 / NULLIF(antal_stk, 0)) STORED;

COMMIT;
