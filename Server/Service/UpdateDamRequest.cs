namespace Service;

public record UpdateDamRequest(
    string? Tank,
    string? Status,
    int FishAmount,
    decimal BiomassKg,
    decimal? TempC,
    decimal FeedFedKg,
    decimal? MaalVaegtGr,
    int? FoderId,
    string? Feeder,
    string? Pipe);
