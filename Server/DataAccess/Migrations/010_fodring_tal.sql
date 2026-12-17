-- A fodring row keeps the pond's numbers that morning, before the day's deaths and growth, so earlier
-- feeding sheets can be shown and printed again as they were.
-- Applied to the shared Neon database on 2026-12-17, when the fodring table had no rows.

BEGIN;

ALTER TABLE fodring ADD COLUMN antal_stk integer NOT NULL CHECK (antal_stk >= 0);
ALTER TABLE fodring ADD COLUMN biomasse_kg numeric(14, 3) NOT NULL CHECK (biomasse_kg >= 0);
ALTER TABLE fodring ADD COLUMN temp_c numeric(5, 2);
ALTER TABLE fodring ADD COLUMN pille_mm numeric(5, 2);

COMMIT;
