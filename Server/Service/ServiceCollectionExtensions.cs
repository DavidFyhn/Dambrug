using DataAccess;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Service;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the services and the data access layer below them, so Api only needs to know this layer.</summary>
    public static IServiceCollection AddServices(this IServiceCollection services, string connectionString)
    {
        services.AddDataAccess(connectionString);
        services.AddSingleton<DambrugPasswords>();
        services.AddSingleton<ILoginService, LoginService>();
        services.AddSingleton<IDatabaseStatusService, DatabaseStatusService>();
        services.AddSingleton<IDammeService, DammeService>();
        services.AddSingleton<IFoderService, FoderService>();
        services.AddSingleton<IFiskeartService, FiskeartService>();
        services.AddSingleton<IFodringsarkService, FodringsarkService>();
        services.AddSingleton<IFodringService, FodringService>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
