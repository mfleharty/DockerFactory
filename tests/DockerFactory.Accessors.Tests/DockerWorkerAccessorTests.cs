using Docker.DotNet;
using Docker.DotNet.Models;
using DockerFactory.Accessors.Docker;
using DockerFactory.Contracts.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockerFactory.Accessors.Tests;

/// <summary>
/// Runs a real container from the worker image, with a job name that does not
/// exist, so it exits straight away without touching GitHub. Needs Docker and
/// the image: docker compose build worker. Skip with --filter Category!=Docker.
/// </summary>
[Trait("Category", "Docker")]
public sealed class DockerWorkerAccessorTests : IDisposable
{
    private readonly string _logs = Path.Combine(Path.GetTempPath(), $"dockerfactory-test-{Guid.NewGuid():N}");
    private readonly IDockerClient _docker = new DockerClientConfiguration().CreateClient();

    [Fact]
    public async Task A_job_runs_in_a_container_that_is_logged_and_then_removed()
    {
        var accessor = new DockerWorkerAccessor(_docker,
            new FactoryOptions { LogDirectory = _logs, WorkerImage = "dockerfactory-worker" },
            NullLogger<DockerWorkerAccessor>.Instance);
        var jobId = $"test-{Guid.NewGuid().ToString("N")[..8]}";

        var result = await accessor.RunAsync(new WorkerRequest(jobId, "no-such-job", [], new Dictionary<string, string>()), default);

        Assert.Equal(64, result.ExitCode); // entrypoint.sh: unknown job
        Assert.Contains("implement", await File.ReadAllTextAsync(Path.Combine(_logs, $"{jobId}.log")));
        var left = await _docker.Containers.ListContainersAsync(new ContainersListParameters
        {
            All = true,
            Filters = new Dictionary<string, IDictionary<string, bool>> { ["label"] = new Dictionary<string, bool> { [$"{DockerWorkerAccessor.JobLabel}={jobId}"] = true } },
        });
        Assert.Empty(left);
    }

    public void Dispose()
    {
        _docker.Dispose();
        if (Directory.Exists(_logs)) Directory.Delete(_logs, recursive: true);
    }
}
