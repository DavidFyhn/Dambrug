namespace DataAccess;

public record Dam(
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
    DateTimeOffset? SidsteUpdateDato);

public record DamUpdate(
    string Tank,
    string Status,
    int FishAmount,
    decimal BiomassKg,
    decimal? TempC,
    decimal FeedFedKg,
    decimal? MaalVaegtGr,
    int? FoderId,
    string? Feeder,
    string? Pipe);
