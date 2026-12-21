using Microsoft.Extensions.DependencyInjection;

namespace DataAccess;

public static class DataAccessServiceCollectionExtensions
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => Postgres.CreateDataSource(connectionString));
        services.AddSingleton<IDatabaseCheck, DatabaseCheck>();
        services.AddSingleton<IDambrugAccounts, DambrugAccounts>();
        services.AddSingleton<IDammeRepository, DammeRepository>();
        services.AddSingleton<IFoderRepository, FoderRepository>();
        services.AddSingleton<IFcrRepository, FcrRepository>();
        services.AddSingleton<IFoderAnbefalingRepository, FoderAnbefalingRepository>();
        services.AddSingleton<IFiskeartRepository, FiskeartRepository>();
        services.AddSingleton<IHaendelseRepository, HaendelseRepository>();
        services.AddSingleton<IDambrugIndstillingerRepository, DambrugIndstillingerRepository>();
        services.AddSingleton<IFodringRepository, FodringRepository>();
        return services;
    }
}
