namespace DockerFactory.Contracts.Managers;

/// <summary>
/// The orchestrator's decisions: what to claim, how many workers run, and
/// cleaning up after a worker that died. A client calls it on a timer.
/// </summary>
public interface IFactoryManager
{
    int RunningCount { get; }

    /// <summary>The jobs still running, so a client can wait for them when it stops.</summary>
    IReadOnlyCollection<Task> RunningJobs { get; }

    /// <summary>Creates the labels and clears up after an orchestrator that stopped mid-job.</summary>
    Task StartupAsync(CancellationToken ct);

    /// <summary>One poll. Returns how many jobs it started. Jobs keep running after it returns.</summary>
    Task<int> PollAsync(CancellationToken ct);
}
