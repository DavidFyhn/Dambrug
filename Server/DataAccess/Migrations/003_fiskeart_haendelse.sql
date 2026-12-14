-- Fish species, and a history of what happens to each pond (hændelser).
-- First event types: indkøb (purchase) and klækning (hatching). Later: død, salg, flyt, prøvevejning, ...
-- Applied to the shared Neon database on 2026-12-14.

BEGIN;

CREATE TABLE fiskeart (
    id   integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    navn text NOT NULL UNIQUE CHECK (btrim(navn) <> '')
);

INSERT INTO fiskeart (navn) VALUES ('Regnbueørred');

-- The species currently in the pond. A pond holds one species at a time.
ALTER TABLE damme ADD COLUMN fiskeart_id integer REFERENCES fiskeart (id);

CREATE TABLE haendelse (
    id           integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    dam_id       integer        NOT NULL REFERENCES damme (id) ON DELETE CASCADE,
    type         text           NOT NULL CHECK (type IN ('indkoeb', 'klaekning')),
    dato         date           NOT NULL,
    fiskeart_id  integer        REFERENCES fiskeart (id),
    -- Always positive; the type says whether fish came in or went out.
    antal_stk    integer        NOT NULL CHECK (antal_stk > 0),
    biomasse_kg  numeric(14, 3) NOT NULL CHECK (biomasse_kg > 0),
    gns_vaegt_gr numeric GENERATED ALWAYS AS (biomasse_kg * 1000 / antal_stk) STORED,
    note         text,
    oprettet     timestamptz    NOT NULL DEFAULT now()
);

CREATE INDEX haendelse_dam_dato_idx ON haendelse (dam_id, dato DESC, id DESC);

COMMIT;
