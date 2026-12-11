namespace Service;

public record UpdateDamRequest(
    string? Tank,
    string? Status,
    int FishAmount,
    decimal BiomassKg,
    decimal? TempC,
    decimal FeedFedKg,
    int? FoderId,
    string? Feeder,
    string? Pipe);
