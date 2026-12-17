using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Service;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        services.AddSingleton<IDammeService, DammeService>();
        services.AddSingleton<IFoderService, FoderService>();
        services.AddSingleton<IFiskeartService, FiskeartService>();
        services.AddSingleton<IFodringsarkService, FodringsarkService>();
        services.AddSingleton<IFodringService, FodringService>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
