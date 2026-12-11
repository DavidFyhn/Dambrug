using DataAccess;

namespace Service;

public record FoderDto(int Id, string Fodertype, decimal? Foderkoefficient, decimal? PilleStorrelseMm);

public interface IFoderService
{
    Task<List<FoderDto>> GetAllAsync(CancellationToken cancellationToken = default);
}

public class FoderService(IFoderRepository repository) : IFoderService
{
    public async Task<List<FoderDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var foder = await repository.GetAllAsync(cancellationToken);
        return foder.Select(f => new FoderDto(f.Id, f.Fodertype, f.Foderkoefficient, f.PilleStorrelseMm)).ToList();
    }
}
