using DataAccess;

namespace Tests;

// Fakes shared by the feeding sheet and feeding registration tests.

/// <summary>Feed 1 at 50-60 g: 1.14 % at 10 °C and 1.32 % at 12 °C, 3 mm pellets. Best Practice FCR 0.75 at 50 g, 0.81 at 100 g.</summary>
internal static class FoderData
{
    public static readonly DateOnly Today = new(2026, 12, 14);
    public static readonly DateTimeOffset Updated = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    public static readonly FoderAnbefaling[] TabelRows =
    [
        new(1, 50m, 60m, 3m, 10m, 1.14m),
        new(1, 50m, 60m, 3m, 12m, 1.32m),
    ];

    /// <summary>1000 fish, 55 kg (55 g), 10 °C, feed 1.</summary>
    public static Dam SampleDam(int id = 7, int fisk = 1000, decimal kg = 55m) =>
        new(id, $"T{id}", "active", fisk, fisk > 0 ? kg * 1000 / fisk : null, kg, 10m, 0m, 1, "Foder 1", null, null, Updated);
}

internal sealed class FakeIndstillinger(int? dage, DateOnly? fodretTil = null) : IDambrugIndstillingerRepository
{
    public int? Dage { get; private set; } = dage;
    public DateOnly? FodretTil { get; set; } = fodretTil;
    public int FodringerPrDag { get; private set; } = 1;

    public Task<DambrugIndstillinger?> GetAsync(int dambrugId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Dage is { } d ? new DambrugIndstillinger(d, FodretTil, FodringerPrDag) : null);

    public Task<bool> SetFodringerPrDagAsync(int dambrugId, int fodringer, CancellationToken cancellationToken = default)
    {
        if (Dage is null) return Task.FromResult(false);
        FodringerPrDag = fodringer;
        return Task.FromResult(true);
    }

    public Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default)
    {
        if (Dage is null) return Task.FromResult(false);
        Dage = dage;
        return Task.FromResult(true);
    }
}

/// <summary>Only listing ponds is used by the feeding sheet and the registration.</summary>
internal sealed class FakeDamme(List<Dam> damme) : IDammeRepository
{
    public List<Dam> Damme { get; } = damme;

    public Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default) => Task.FromResult(Damme.ToList());
    public Task<Dam> CreateAsync(int dambrugId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Dam?> GetByIdAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Damme.SingleOrDefault(d => d.Id == damId));
    public Task<bool> DeleteAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Dam?> AddFishAsync(int dambrugId, int damId, FiskTilfoejelse fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Dam?> RemoveFishAsync(int dambrugId, int damId, FiskFjernelse fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<(Dam Fra, Dam Til)?> MoveFishAsync(int dambrugId, int fraDamId, int tilDamId, FiskFlytning fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<VejningResultat?> WeighAsync(int dambrugId, int damId, Proevevejning vejning, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> SetFoderOgTempAsync(int dambrugId, IReadOnlyCollection<int> damIds, decimal? tempC, int? foderId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Applies a registered day to the fake ponds and settings like the SQL does, and records the calls.</summary>
internal sealed class FakeFodring(FakeDamme damme, FakeIndstillinger indstillinger) : IFodringRepository
{
    public List<(DateOnly Dato, DateOnly? Forventet, List<DamFodring> Damme)> Kald { get; } = [];
    public bool Fejl { get; set; }

    public Task<bool> RegistrerDagAsync(int dambrugId, DateOnly dato, DateOnly? forventetFodretTil, IReadOnlyList<DamFodring> list,
        CancellationToken cancellationToken = default)
    {
        Kald.Add((dato, forventetFodretTil, list.ToList()));
        if (Fejl || indstillinger.FodretTil != forventetFodretTil) return Task.FromResult(false);

        foreach (var f in list)
        {
            var i = damme.Damme.FindIndex(d => d.Id == f.DamId);
            var dam = damme.Damme[i];
            var antal = dam.FishAmount!.Value - f.DoedeStk;
            var kg = antal == 0 ? 0 : dam.BiomassKg!.Value - f.DoedeKg + f.TilvaekstKg;
            damme.Damme[i] = dam with { FishAmount = antal, BiomassKg = kg, AvgWeightGr = antal > 0 ? kg * 1000 / antal : null };
        }
        indstillinger.FodretTil = dato;
        return Task.FromResult(true);
    }

    public List<DateOnly> Fortrudt { get; } = [];

    /// <summary>What the next undo answers. Fortrudt moves the registered-to date one day back; the ponds are not touched.</summary>
    public FortrydResultat FortrydSvar { get; set; } = FortrydResultat.Fortrudt;

    public Task<FortrydResultat> FortrydDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default)
    {
        Fortrudt.Add(dato);
        if (FortrydSvar == FortrydResultat.Fortrudt) indstillinger.FodretTil = dato.AddDays(-1);
        return Task.FromResult(FortrydSvar);
    }

    public List<FodringRaekke> Raekker { get; } = [];

    /// <summary>Registered days for earlier feeding sheets.</summary>
    public SortedDictionary<DateOnly, List<FodringSeddelRaekke>> Sedler { get; } = [];

    public Task<List<FodringSeddelRaekke>> GetDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default) =>
        Task.FromResult(Sedler.TryGetValue(dato, out var rows) ? rows.ToList() : []);

    public Task<DateOnly?> GetFoersteDagAsync(int dambrugId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Sedler.Count > 0 ? Sedler.Keys.First() : (DateOnly?)null);

    public Task<List<FodringRaekke>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Raekker.ToList());
}

/// <summary>Deaths for the feeding sheet; filters by date like the SQL.</summary>
internal sealed class FakeDoede(params DoedeDag[] rows) : IHaendelseRepository
{
    public Task<List<Haendelse>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<List<DoedeDag>> GetDoedeAsync(int dambrugId, DateOnly fra, DateOnly til, CancellationToken cancellationToken = default) =>
        Task.FromResult(rows.Where(r => r.Dato >= fra && r.Dato <= til).ToList());
}

internal sealed class FakeFcr : IFcrRepository
{
    public Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new List<FcrPoint> { new(50m, 0.68m, 0.75m), new(100m, 0.74m, 0.81m) });
}

internal sealed class FakeAnbefalinger : IFoderAnbefalingRepository
{
    public Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(FoderData.TabelRows.Where(r => foderIds.Contains(r.FoderId)).ToList());
}

/// <summary>A clock fixed at 14 December 2026, noon UTC.</summary>
internal sealed class FixedTime14Dec : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
