using DataAccess;
using Service;

namespace Tests;

public class DammeServiceTests
{
    private static readonly DateTimeOffset Updated = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class FakeDammeRepository(List<Dam> damme) : IDammeRepository
    {
        public int? RequestedDambrugId { get; private set; }
        public DamUpdate? LastUpdate { get; private set; }

        public Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default)
        {
            RequestedDambrugId = dambrugId;
            return Task.FromResult(damme);
        }

        public Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, CancellationToken cancellationToken = default)
        {
            LastUpdate = update;
            var existing = damme.SingleOrDefault(d => d.Id == damId);
            return Task.FromResult(existing is null ? null : existing with
            {
                Tank = update.Tank,
                Status = update.Status,
                FishAmount = update.FishAmount,
                BiomassKg = update.BiomassKg,
                TempC = update.TempC,
                FeedFedKg = update.FeedFedKg,
                MaalVaegtGr = update.MaalVaegtGr,
                FoderId = update.FoderId,
                Feeder = update.Feeder,
                Pipe = update.Pipe,
            });
        }
    }

    private sealed class FakeFoderRepository(params int[] ids) : IFoderRepository
    {
        public Task<List<Foder>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Select(id => new Foder(id, $"Foder {id}", 1m, 3m)).ToList());

        public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Contains(id));
    }

    private sealed class FakeFcrRepository(params FcrPoint[] points) : IFcrRepository
    {
        public Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(points.ToList());
    }

    // Three points from the real curve (Best Practice: 0.81, 0.84, 0.87).
    private static readonly FcrPoint[] Curve =
    [
        new(100m, 0.74m, 0.81m),
        new(150m, 0.77m, 0.84m),
        new(200m, 0.79m, 0.87m),
    ];

    // 1000 fish x 100 g = 100 kg biomass, so the database computes avg weight 100 g.
    private static Dam SampleDam(int id = 7, decimal? maalVaegtGr = 200m) =>
        new(id, "T1", "active", 1000, 100m, maalVaegtGr, 100m, 12.3m, 4.5m, 1, "Foder 1", "F1", "P2", Updated);

    private static UpdateDamRequest ValidRequest() =>
        new("T1", "active", 1000, 250m, 11.5m, 3.2m, 300m, 1, "F1", "P2");

    private static DammeService CreateService(FakeDammeRepository repository, params FcrPoint[] curve) =>
        new(repository, new FakeFoderRepository(1), new FakeFcrRepository(curve.Length == 0 ? Curve : curve));

    [Fact]
    public async Task ReturnsDammeForDambrugAsDtos()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).GetForDambrugAsync(3);

        Assert.Equal(3, repository.RequestedDambrugId);
        var dam = Assert.Single(result);
        // Feed per fish 100 -> 200 g = (0.81 + 0.84) / 2 x 50 + (0.84 + 0.87) / 2 x 50 = 84 g, x 1000 fish = 84 kg.
        Assert.Equal(new DamDto(7, "T1", "active", 1000, 100m, 200m, 100m, 12.3m, 4.5m, 1, "Foder 1", "F1", "P2", Updated, 0.81m, 84m), dam);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task RejectsInvalidDambrugId(int dambrugId)
    {
        var service = CreateService(new FakeDammeRepository([]));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetForDambrugAsync(dambrugId));
    }

    [Fact]
    public async Task UpdateSavesTrimmedValuesAndReturnsUpdatedDam()
    {
        var repository = new FakeDammeRepository([SampleDam()]);
        var request = ValidRequest() with { Tank = "  T9 ", Feeder = "   ", Pipe = " P3 " };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
        Assert.Equal("T9", result.Tank);
        Assert.Equal(new DamUpdate("T9", "active", 1000, 250m, 11.5m, 3.2m, 300m, 1, null, "P3"), repository.LastUpdate);
    }

    [Fact]
    public async Task UpdateReturnsNullWhenDamDoesNotExist()
    {
        var result = await CreateService(new FakeDammeRepository([])).UpdateAsync(3, 99, ValidRequest());

        Assert.Null(result);
    }

    public static TheoryData<UpdateDamRequest, string> InvalidRequests => new()
    {
        { ValidRequest() with { Tank = " " }, "tank" },
        { ValidRequest() with { Status = null }, "status" },
        { ValidRequest() with { FishAmount = -1 }, "fishAmount" },
        { ValidRequest() with { BiomassKg = -0.5m }, "biomassKg" },
        { ValidRequest() with { BiomassKg = 1.2345m }, "biomassKg" },
        { ValidRequest() with { FishAmount = 0, BiomassKg = 10m }, "biomassKg" },
        { ValidRequest() with { FeedFedKg = -1m }, "feedFedKg" },
        { ValidRequest() with { TempC = 1000m }, "tempC" },
        { ValidRequest() with { TempC = 10.123m }, "tempC" },
        { ValidRequest() with { FoderId = 42 }, "foderId" },
        { ValidRequest() with { MaalVaegtGr = 0m }, "maalVaegtGr" },
        { ValidRequest() with { MaalVaegtGr = 1_000_000m }, "maalVaegtGr" },
        { ValidRequest() with { MaalVaegtGr = 300.123m }, "maalVaegtGr" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task UpdateRejectsInvalidInput(UpdateDamRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).UpdateAsync(3, 7, request));

        Assert.Contains(field, exception.Errors.Keys);
        Assert.Null(repository.LastUpdate);
    }

    [Fact]
    public async Task UpdateAllowsTrailingZerosEmptyPondAndNoTemperatureOrFoder()
    {
        var repository = new FakeDammeRepository([SampleDam()]);
        var request = ValidRequest() with { FishAmount = 0, BiomassKg = 0.000m, FeedFedKg = 2.5000m, TempC = null, FoderId = null, MaalVaegtGr = null };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(150)]
    public void NoSuggestionWithoutTargetOrFish(int? fishAmount)
    {
        var noTarget = SampleDam(maalVaegtGr: null);
        var noFish = SampleDam() with { FishAmount = 0, AvgWeightGr = null };
        var curve = new FcrCurve(Curve.Select(p => (p.VaegtGr, p.FcrBestPractice)));

        Assert.Null(DammeService.FoderForslagKg(fishAmount is null ? noTarget : noFish, curve));
    }

    [Fact]
    public void SuggestionIsZeroWhenTargetReached()
    {
        var curve = new FcrCurve(Curve.Select(p => (p.VaegtGr, p.FcrBestPractice)));

        Assert.Equal(0m, DammeService.FoderForslagKg(SampleDam(maalVaegtGr: 90m), curve));
    }

    [Fact]
    public async Task NoFcrOrSuggestionWhenCurveTableIsEmpty()
    {
        var service = new DammeService(new FakeDammeRepository([SampleDam()]), new FakeFoderRepository(1), new FakeFcrRepository());

        var dam = Assert.Single(await service.GetForDambrugAsync(3));

        Assert.Null(dam.Fcr);
        Assert.Null(dam.FoderForslagKg);
    }
}
