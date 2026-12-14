namespace Service;

/// <summary>
/// A pond's editable fields. Note is the reason for a correction: it is saved in the history
/// when the fish count or biomass changes.
/// </summary>
public record UpdateDamRequest(
    string? Tank,
    string? Status,
    int FishAmount,
    decimal BiomassKg,
    decimal? TempC,
    decimal FeedFedKg,
    int? FoderId,
    string? Feeder,
    string? Pipe,
    string? Note = null);
