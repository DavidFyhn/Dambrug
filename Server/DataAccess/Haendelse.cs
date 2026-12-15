namespace DataAccess;

/// <summary>Event types stored in haendelse.type.</summary>
public static class HaendelseType
{
    // Fish in.
    public const string Indkoeb = "indkoeb";
    public const string Klaekning = "klaekning";

    // Fish out.
    public const string Doed = "doed";
    public const string Salg = "salg";
    public const string Fejlberegning = "fejlberegning";

    // Fish moved between two ponds: one event on each pond.
    public const string FlytUd = "flyt_ud";
    public const string FlytInd = "flyt_ind";

    // A manual correction of the pond's count or biomass: records the numbers before and after.
    public const string Rettelse = "rettelse";

    // A sample weighing: the sample's count and weight, and the pond's numbers before.
    public const string Proevevejning = "proevevejning";
}

/// <summary>A weighed sample of AntalStk fish weighing BiomasseKg in total.</summary>
public record Proevevejning(DateOnly Dato, int AntalStk, decimal BiomasseKg, string? Note);

/// <summary>The pond after a sample weighing, and its fish count and biomass just before.</summary>
public record VejningResultat(Dam Dam, int FoerAntalStk, decimal FoerBiomasseKg);

/// <summary>
/// Date and reason recorded as a rettelse when a pond is created or edited and its fish count
/// or biomass changes.
/// </summary>
public record Rettelse(DateOnly Dato, string? Note);

/// <summary>Fish going into a pond, from a purchase or a hatching.</summary>
public record FiskTilfoejelse(string Type, DateOnly Dato, int FiskeartId, int AntalStk, decimal BiomasseKg, string? Note);

/// <summary>
/// Fish leaving a pond. If AntalStk is every fish in the pond, the pond's biomass becomes 0;
/// BiomasseKg is still what is recorded in the history (e.g. the weighed sale).
/// </summary>
public record FiskFjernelse(string Type, DateOnly Dato, int AntalStk, decimal BiomasseKg, string? Note);

/// <summary>Fish moved from one pond to another on the same dambrug.</summary>
public record FiskFlytning(DateOnly Dato, int AntalStk, decimal BiomasseKg, string? Note);

/// <summary>
/// One row of a pond's history. ModpartDamId/ModpartTank is the other pond in a move.
/// For a rettelse, AntalStk/BiomasseKg are the numbers after and FraAntalStk/FraBiomasseKg the numbers before;
/// GnsVaegtGr is null when the correction empties the pond.
/// For a proevevejning, AntalStk/BiomasseKg/GnsVaegtGr are the sample, and FraAntalStk/FraBiomasseKg
/// the pond's numbers just before the weighing.
/// </summary>
public record Haendelse(
    int Id,
    int DamId,
    string Type,
    DateOnly Dato,
    int? FiskeartId,
    string? Fiskeart,
    int AntalStk,
    decimal BiomasseKg,
    decimal? GnsVaegtGr,
    string? Note,
    DateTimeOffset Oprettet,
    int? ModpartDamId = null,
    string? ModpartTank = null,
    int? FraAntalStk = null,
    decimal? FraBiomasseKg = null);
