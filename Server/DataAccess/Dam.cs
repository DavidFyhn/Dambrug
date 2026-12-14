namespace DataAccess;

public record Dam(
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
    int? FiskeartId = null,
    string? Fiskeart = null);

public record DamUpdate(
    string Tank,
    string Status,
    int FishAmount,
    decimal BiomassKg,
    decimal? TempC,
    decimal FeedFedKg,
    int? FoderId,
    string? Feeder,
    string? Pipe);
