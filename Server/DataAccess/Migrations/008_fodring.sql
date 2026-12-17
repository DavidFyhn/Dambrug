-- Registering the feeding sheet afterwards: what each pond was actually fed each day.
-- dambrug.fodret_til is the last day that has been registered for the dambrug (null: not started).
-- Each registered day gives a fodring row per pond with fish; deaths go in haendelse as 'doed'.
-- Applied to the shared Neon database on 2026-12-17.

BEGIN;

ALTER TABLE dambrug ADD COLUMN fodret_til date;

CREATE TABLE fodring (
    id            integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    dam_id        integer        NOT NULL REFERENCES damme (id) ON DELETE CASCADE,
    dato          date           NOT NULL,
    foder_id      integer        REFERENCES foder (id),
    -- What the pond was fed, and what the sheet suggested (null if no suggestion could be worked out).
    foder_kg      numeric(14, 3) NOT NULL CHECK (foder_kg >= 0),
    foreslaaet_kg numeric(14, 3) CHECK (foreslaaet_kg >= 0),
    -- Growth added to the pond's biomass: foder_kg / FCR at the day's average weight.
    tilvaekst_kg  numeric(14, 3) NOT NULL CHECK (tilvaekst_kg >= 0),
    oprettet      timestamptz    NOT NULL DEFAULT now(),
    UNIQUE (dam_id, dato)
);

COMMIT;
