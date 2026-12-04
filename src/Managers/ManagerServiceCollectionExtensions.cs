using DockerFactory.Contracts.Managers;
using Microsoft.Extensions.DependencyInjection;

namespace DockerFactory.Managers;

public static class ManagerServiceCollectionExtensions
{
    public static IServiceCollection AddFactoryManagers(this IServiceCollection services)
    {
        // One instance: it holds the set of running jobs.
        services.AddSingleton<IFactoryManager, FactoryManager>();
        return services;
    }
}
