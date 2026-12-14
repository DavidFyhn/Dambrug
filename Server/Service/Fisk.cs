using DataAccess;

namespace Service;

/// <summary>
/// Fish going into a pond from a purchase ("indkoeb") or a hatching ("klaekning").
/// Give two of AntalStk, GnsVaegtGr and BiomasseKg; the service works out the third.
/// </summary>
public record TilfoejFiskRequest(
    string? Type,
    DateOnly? Dato,
    int? FiskeartId,
    int? AntalStk,
    decimal? GnsVaegtGr,
    decimal? BiomasseKg,
    string? Note);

/// <summary>
/// Fish leaving a pond: "doed", "salg" or "fejlberegning". Give AntalStk, BiomasseKg or both.
/// With only one, the other is worked out from the pond's current average weight.
/// </summary>
public record FjernFiskRequest(string? Type, DateOnly? Dato, int? AntalStk, decimal? BiomasseKg, string? Note);

/// <summary>Fish moved to another pond on the same dambrug. Give AntalStk, BiomasseKg or both, as for FjernFiskRequest.</summary>
public record FlytFiskRequest(int? TilDamId, DateOnly? Dato, int? AntalStk, decimal? BiomasseKg, string? Note);

/// <summary>Both ponds after a move.</summary>
public record FlytResultat(DamDto Fra, DamDto Til);

/// <summary>
/// One history row. For a rettelse, AntalStk/BiomasseKg are the numbers after the correction and
/// FraAntalStk/FraBiomasseKg the numbers before; GnsVaegtGr is null if the pond was emptied.
/// </summary>
/// <param name="ModpartDamId">The other pond in a move.</param>
/// <param name="ModpartTank">The other pond's tank name in a move.</param>
public record HaendelseDto(
    int Id,
    string Type,
    DateOnly Dato,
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

public record FiskeartDto(int Id, string Navn);

public interface IFiskeartService
{
    Task<List<FiskeartDto>> GetAllAsync(CancellationToken cancellationToken = default);
}

public class FiskeartService(IFiskeartRepository repository) : IFiskeartService
{
    public async Task<List<FiskeartDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var arter = await repository.GetAllAsync(cancellationToken);
        return arter.Select(a => new FiskeartDto(a.Id, a.Navn)).ToList();
    }
}
