using Docker.DotNet;
using Docker.DotNet.Models;
using DockerFactory.Contracts.Accessors;
using DockerFactory.Contracts.Models;
using Microsoft.Extensions.Logging;

namespace DockerFactory.Accessors.Docker;

/// <summary>Runs each job in a fresh container from the worker image, through the Docker Engine API.</summary>
public sealed class DockerWorkerAccessor(IDockerClient docker, FactoryOptions options, ILogger<DockerWorkerAccessor> logger) : IWorkerAccessor
{
    /// <summary>Marks the containers this factory owns, so leftovers can be found after a crash.</summary>
    public const string JobLabel = "dockerfactory.job";

    public async Task<WorkerResult> RunAsync(WorkerRequest request, CancellationToken ct)
    {
        Directory.CreateDirectory(options.LogDirectory);
        var logPath = Path.Combine(options.LogDirectory, $"{request.JobId}.log");

        var created = await docker.Containers.CreateContainerAsync(new CreateContainerParameters
        {
            Image = options.WorkerImage,
            Name = $"dockerfactory-{request.JobId}",
            Cmd = [request.Job, .. request.Args],
            Env = request.Env.Select(kv => $"{kv.Key}={kv.Value}").ToList(),
            Labels = new Dictionary<string, string> { [JobLabel] = request.JobId },
        }, ct);

        try
        {
            await docker.Containers.StartContainerAsync(created.ID, new ContainerStartParameters(), ct);
            logger.LogInformation("Job {JobId}: container {Container} started, log {LogPath}", request.JobId, created.ID[..12], logPath);

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(options.JobTimeout);
            var copyLog = CopyLogAsync(created.ID, logPath, limit.Token);
            try
            {
                var exit = await docker.Containers.WaitContainerAsync(created.ID, limit.Token);
                await copyLog.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return new WorkerResult(exit.StatusCode);
            }
            catch (OperationCanceledException)
            {
                // Ten seconds of SIGTERM lets the job script's trap report back before the kill.
                await docker.Containers.StopContainerAsync(created.ID, new ContainerStopParameters { WaitBeforeKillSeconds = 10 }, CancellationToken.None);
                return ct.IsCancellationRequested
                    ? new WorkerResult(-1, Error: "the orchestrator stopped")
                    : new WorkerResult(-1, TimedOut: true);
            }
        }
        finally
        {
            await docker.Containers.RemoveContainerAsync(created.ID, new ContainerRemoveParameters { Force = true }, CancellationToken.None);
            logger.LogInformation("Job {JobId}: container removed", request.JobId);
        }
    }

    public async Task<int> RemoveLeftoversAsync(CancellationToken ct)
    {
        var leftovers = await docker.Containers.ListContainersAsync(new ContainersListParameters
        {
            All = true,
            Filters = new Dictionary<string, IDictionary<string, bool>> { ["label"] = new Dictionary<string, bool> { [JobLabel] = true } },
        }, ct);
        foreach (var c in leftovers)
            await docker.Containers.RemoveContainerAsync(c.ID, new ContainerRemoveParameters { Force = true }, ct);
        return leftovers.Count;
    }

    private async Task CopyLogAsync(string containerId, string path, CancellationToken ct)
    {
        try
        {
            using var stream = await docker.Containers.GetContainerLogsAsync(containerId, tty: false,
                new ContainerLogsParameters { Follow = true, ShowStdout = true, ShowStderr = true, Timestamps = true }, ct);
            await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            await stream.CopyOutputToAsync(Stream.Null, file, file, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "Could not copy the log of container {Container}", containerId[..12]);
        }
    }
}
