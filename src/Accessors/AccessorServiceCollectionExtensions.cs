using Docker.DotNet;
using DockerFactory.Accessors.Docker;
using DockerFactory.Accessors.GitHub;
using DockerFactory.Contracts.Accessors;
using DockerFactory.Contracts.Models;
using Microsoft.Extensions.DependencyInjection;

namespace DockerFactory.Accessors;

public static class AccessorServiceCollectionExtensions
{
    /// <summary>GitHub over REST and workers over the Docker Engine API. Needs a <see cref="FactoryOptions"/> registered.</summary>
    public static IServiceCollection AddFactoryAccessors(this IServiceCollection services)
    {
        services.AddSingleton<IGitHubAccessor>(sp => new GitHubAccessor(new HttpClient(), sp.GetRequiredService<FactoryOptions>()));
        services.AddSingleton<IDockerClient>(sp =>
        {
            var endpoint = sp.GetRequiredService<FactoryOptions>().DockerEndpoint;
            var config = string.IsNullOrWhiteSpace(endpoint)
                ? new DockerClientConfiguration()
                : new DockerClientConfiguration(new Uri(endpoint));
            return config.CreateClient();
        });
        services.AddSingleton<IWorkerAccessor, DockerWorkerAccessor>();
        return services;
    }
}
