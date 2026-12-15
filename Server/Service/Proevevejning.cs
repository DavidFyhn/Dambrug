namespace Service;

/// <summary>A sample weighing: AntalStk fish from the pond, weighing BiomasseKg in total.</summary>
public record ProevevejningRequest(DateOnly? Dato, int? AntalStk, decimal? BiomasseKg, string? Note);

/// <summary>
/// The pond after a sample weighing, with feedback on how the weighing compares to what was recorded.
/// </summary>
/// <param name="Dam">The pond with its new biomass and feed suggestion.</param>
/// <param name="MaaltGnsVaegtGr">The sample's average weight.</param>
/// <param name="BeregnetGnsVaegtGr">The pond's average weight before the weighing; null if it had no biomass.</param>
/// <param name="AfvigelsePct">How much heavier (+) or lighter (−) the fish were than recorded, in %.</param>
/// <param name="FoerBiomasseKg">The pond's biomass before the weighing.</param>
/// <param name="EfterBiomasseKg">The pond's biomass after: fish count × measured average weight.</param>
/// <param name="ForrigeDato">The previous sample weighing of this pond, if any, before this one's date.</param>
/// <param name="ForrigeGnsVaegtGr">The average weight measured at the previous weighing.</param>
/// <param name="Dage">Days since the previous weighing.</param>
/// <param name="TilvaekstGrPrDag">Growth per fish per day since the previous weighing, in grams.</param>
/// <param name="SgrPctPrDag">Specific growth rate since the previous weighing: (ln W2 − ln W1) / days × 100.</param>
/// <param name="Besked">A short message for the user summing up the weighing.</param>
public record ProevevejningResultat(
    DamDto Dam,
    decimal MaaltGnsVaegtGr,
    decimal? BeregnetGnsVaegtGr,
    decimal? AfvigelsePct,
    decimal FoerBiomasseKg,
    decimal EfterBiomasseKg,
    DateOnly? ForrigeDato,
    decimal? ForrigeGnsVaegtGr,
    int? Dage,
    decimal? TilvaekstGrPrDag,
    decimal? SgrPctPrDag,
    string Besked);
