using DockerFactory.Contracts.Models;

namespace DockerFactory.Contracts.Accessors;

/// <summary>Runs factory jobs in worker containers.</summary>
public interface IWorkerAccessor
{
    /// <summary>Starts the container, waits for it, saves its log, and removes it.</summary>
    Task<WorkerResult> RunAsync(WorkerRequest request, CancellationToken ct);

    /// <summary>Removes worker containers left behind by an earlier orchestrator. Returns how many.</summary>
    Task<int> RemoveLeftoversAsync(CancellationToken ct);
}
