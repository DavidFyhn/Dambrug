namespace Service;

/// <summary>
/// A pond's editable fields. Note is the reason for a correction: it is saved in the history
/// when the fish count or biomass changes.
/// </summary>
/// <summary>
/// Temperature and/or feed type for several ponds at once, e.g. the whole dambrug.
/// A null TempC or FoderId leaves that field unchanged in each pond.
/// </summary>
public record FoderOgTempRequest(int[]? DamIds, decimal? TempC, int? FoderId);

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
