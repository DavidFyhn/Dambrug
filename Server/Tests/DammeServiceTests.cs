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
        public (int FarmId, DamUpdate Input)? LastCreate { get; private set; }

        public Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default)
        {
            RequestedDambrugId = dambrugId;
            return Task.FromResult(damme);
        }

        public Task<Dam> CreateAsync(int dambrugId, DamUpdate update, CancellationToken cancellationToken = default)
        {
            LastCreate = (dambrugId, update);
            decimal? weight = update.FishAmount > 0 ? update.BiomassKg * 1000 / update.FishAmount : null;
            return Task.FromResult(new Dam(8, update.Tank, update.Status, update.FishAmount, weight,
                update.BiomassKg, update.TempC, update.FeedFedKg, update.FoderId, null, update.Feeder, update.Pipe, Updated));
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
                FoderId = update.FoderId,
                Feeder = update.Feeder,
                Pipe = update.Pipe,
            });
        }
    }

    private sealed class FakeFoderRepository(params int[] ids) : IFoderRepository
    {
        public Task<List<Foder>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Select(id => new Foder(id, $"Foder {id}", null, null)).ToList());

        public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Contains(id));
    }

    private sealed class FakeFcrRepository(params FcrPoint[] points) : IFcrRepository
    {
        public Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(points.ToList());
    }

    private sealed class FakeAnbefalingRepository(params FoderAnbefaling[] rows) : IFoderAnbefalingRepository
    {
        public Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(rows.Where(r => foderIds.Contains(r.FoderId)).ToList());
    }

    // Two points from the real FCR curve (Best Practice): 0.75 at 50 g and 0.81 at 100 g.
    private static readonly FcrPoint[] Curve = [new(50m, 0.68m, 0.75m), new(100m, 0.74m, 0.81m)];

    // Feed 1 at 50-60 g, from the real table: 1.14 % at 10 °C and 1.32 % at 12 °C.
    private static readonly FoderAnbefaling[] Tabel =
    [
        new(1, 50m, 60m, 3m, 10m, 1.14m),
        new(1, 50m, 60m, 3m, 12m, 1.32m),
    ];

    // 1000 fish x 55 g = 55 kg biomass at 11 °C, fed with feed 1.
    private static Dam SampleDam(int id = 7) =>
        new(id, "T1", "active", 1000, 55m, 55m, 11m, 4.5m, 1, "Foder 1", "F1", "P2", Updated);

    private static UpdateDamRequest ValidRequest() =>
        new("T1", "active", 1000, 250m, 11.5m, 3.2m, 1, "F1", "P2");

    private static DammeService CreateService(FakeDammeRepository repository) =>
        new(repository, new FakeFoderRepository(1), new FakeFcrRepository(Curve), new FakeAnbefalingRepository(Tabel));

    private static (decimal? Pct, decimal? PilleMm, decimal? FoderKg, decimal? TilvaekstKg, string? Besked) Forslag(Dam dam) =>
        DammeService.Forslag(
            dam,
            new FcrCurve(Curve.Select(p => (p.VaegtGr, p.FcrBestPractice))),
            new Dictionary<int, FoderTabel> { [1] = new FoderTabel(Tabel) });

    [Fact]
    public async Task ReturnsDammeWithFeedSuggestion()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).GetForDambrugAsync(3);

        Assert.Equal(3, repository.RequestedDambrugId);
        var dam = Assert.Single(result);
        // FCR at 55 g = 0.75 + 0.06 x 5/50 = 0.756 -> 0.76.
        // 11 °C is halfway between 1.14 and 1.32 -> 1.23 %. Feed = 55 kg x 1.23 % = 0.6765 kg -> 0.68.
        // Expected growth = 0.6765 / 0.756 = 0.8948 kg -> 0.89.
        Assert.Equal(
            new DamDto(7, "T1", "active", 1000, 55m, 55m, 11m, 4.5m, 1, "Foder 1", "F1", "P2", Updated,
                0.76m, 1.23m, 3m, 0.68m, 0.89m, null),
            dam);
    }

    [Fact]
    public void NoSuggestionAndNoMessageForEmptyPond()
    {
        var forslag = Forslag(SampleDam() with { FishAmount = 0, AvgWeightGr = null, BiomassKg = 0m });

        Assert.Equal((null, null, null, null, null), forslag);
    }

    [Fact]
    public void AsksForFeedTypeWhenMissing()
    {
        var forslag = Forslag(SampleDam() with { FoderId = null });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("fodertype", forslag.Besked);
    }

    [Fact]
    public void AsksForTemperatureWhenMissing()
    {
        var forslag = Forslag(SampleDam() with { TempC = null });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("temperaturen", forslag.Besked);
    }

    [Fact]
    public void ExplainsWhenFishDoNotFitTheFeed()
    {
        var forslag = Forslag(SampleDam() with { AvgWeightGr = 250m, BiomassKg = 250m });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("passer ikke til foderet", forslag.Besked);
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
    public async Task CreateSavesToTheSelectedFarmAndReturnsTheFeedingSuggestion()
    {
        var repository = new FakeDammeRepository([]);
        var request = new UpdateDamRequest("  T8 ", "active", 1000, 55m, 11m, 0m, 1, null, null);

        var result = await CreateService(repository).CreateAsync(3, request);

        Assert.Equal((3, new DamUpdate("T8", "active", 1000, 55m, 11m, 0m, 1, null, null)), repository.LastCreate!.Value);
        Assert.Equal(8, result.Id);
        Assert.Equal(0.68m, result.FoderForslagKg);
    }

    [Fact]
    public async Task CreateAllowsAnEmptyPondWithoutFeedTypeOrTemperature()
    {
        var repository = new FakeDammeRepository([]);
        var request = new UpdateDamRequest("T8", "active", 0, 0m, null, 0m, null, null, null);

        var result = await CreateService(repository).CreateAsync(3, request);

        Assert.Equal("T8", result.Tank);
        Assert.Equal(0, result.FishAmount);
        Assert.Null(result.FoderForslagKg);
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task CreateRejectsInvalidInput(UpdateDamRequest request, string field)
    {
        var repository = new FakeDammeRepository([]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).CreateAsync(3, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastCreate);
    }

    [Fact]
    public async Task UpdateSavesTrimmedValuesAndReturnsUpdatedDam()
    {
        var repository = new FakeDammeRepository([SampleDam()]);
        var request = ValidRequest() with { Tank = "  T9 ", Feeder = "   ", Pipe = " P3 " };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
        Assert.Equal("T9", result.Tank);
        Assert.Equal(new DamUpdate("T9", "active", 1000, 250m, 11.5m, 3.2m, 1, null, "P3"), repository.LastUpdate);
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
        var request = ValidRequest() with { FishAmount = 0, BiomassKg = 0.000m, FeedFedKg = 2.5000m, TempC = null, FoderId = null };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
    }
}
