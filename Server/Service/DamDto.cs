namespace Service;

/// <param name="Fcr">Best Practice FCR at the pond's current average weight.</param>
/// <param name="FoderForslagKg">Suggested feed in kg to bring the fish from their current average weight to MaalVaegtGr.</param>
public record DamDto(
    int Id,
    string? Tank,
    string? Status,
    int? FishAmount,
    decimal? AvgWeightGr,
    decimal? MaalVaegtGr,
    decimal? BiomassKg,
    decimal? TempC,
    decimal? FeedFedKg,
    int? FoderId,
    string? Fodertype,
    string? Feeder,
    string? Pipe,
    DateTimeOffset? SidsteUpdateDato,
    decimal? Fcr,
    decimal? FoderForslagKg);
