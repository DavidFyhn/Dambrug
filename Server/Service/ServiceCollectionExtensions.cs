using Microsoft.Extensions.DependencyInjection;

namespace Service;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        services.AddSingleton<IDammeService, DammeService>();
        services.AddSingleton<IFoderService, FoderService>();
        return services;
    }
}
