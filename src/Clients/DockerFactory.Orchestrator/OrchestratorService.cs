using DockerFactory.Contracts.Managers;
using DockerFactory.Contracts.Models;

namespace DockerFactory.Orchestrator;

/// <summary>The polling loop. All decisions are in the <see cref="IFactoryManager"/>.</summary>
public sealed class OrchestratorService(IFactoryManager factory, FactoryOptions options, ILogger<OrchestratorService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Watching {Repo} for {Prefix}:* labels every {Interval}s, at most {Max} workers",
            options.Repo, options.LabelPrefix, options.PollInterval.TotalSeconds, options.MaxWorkers);

        await factory.StartupAsync(stoppingToken);

        using var timer = new PeriodicTimer(options.PollInterval);
        do
        {
            try
            {
                var started = await factory.PollAsync(stoppingToken);
                if (started > 0) logger.LogInformation("Started {Started} job(s); {Running} running", started, factory.RunningCount);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A failed poll (GitHub down, a bad token) must not stop the loop.
                logger.LogError(e, "Poll failed; trying again next time");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // Cancelling stops the containers; then each job reports back on its issue.
        await base.StopAsync(cancellationToken);
        await Task.WhenAll(factory.RunningJobs).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
