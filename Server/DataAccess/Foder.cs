namespace DataAccess;

/// <summary>A feed product. Pellet size depends on fish size and is found in foder_anbefaling.</summary>
public record Foder(int Id, string Fodertype, decimal? Foderkoefficient, decimal? PilleStorrelseMm);
