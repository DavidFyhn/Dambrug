namespace Service;

/// <param name="Fcr">Best Practice FCR at the pond's current average weight.</param>
/// <param name="AnbefalingPct">Recommended feed per day in % of biomass at 100 % growth (from the feeding table).</param>
/// <param name="AnbefaletPilleMm">Recommended pellet size for the fish size.</param>
/// <param name="FoderForslagKg">Suggested feed per day in kg: biomass x AnbefalingPct.</param>
/// <param name="ForventetTilvaekstKg">Expected growth per day in kg when fed FoderForslagKg: FoderForslagKg / Fcr.</param>
/// <param name="ForslagBesked">Why there is no suggestion, e.g. missing temperature or fish too big for the feed.</param>
public record DamDto(
    int Id,
    string? Tank,
    string? Status,
    int? FishAmount,
    decimal? AvgWeightGr,
    decimal? BiomassKg,
    decimal? TempC,
    decimal? FeedFedKg,
    int? FoderId,
    string? Fodertype,
    string? Feeder,
    string? Pipe,
    DateTimeOffset? SidsteUpdateDato,
    decimal? Fcr,
    decimal? AnbefalingPct,
    decimal? AnbefaletPilleMm,
    decimal? FoderForslagKg,
    decimal? ForventetTilvaekstKg,
    string? ForslagBesked,
    int? FiskeartId = null,
    string? Fiskeart = null);
