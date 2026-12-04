using System.Collections.Concurrent;
using DockerFactory.Contracts.Accessors;
using DockerFactory.Contracts.Managers;
using DockerFactory.Contracts.Models;
using Microsoft.Extensions.Logging;

namespace DockerFactory.Managers;

/// <summary>
/// Each poll finds labelled issues, claims them, and starts a worker for each,
/// up to <see cref="FactoryOptions.MaxWorkers"/>, never two at once on one
/// issue. When a worker ends, the manager checks that it reported back, and
/// reports for it if it did not.
/// </summary>
public sealed class FactoryManager(IGitHubAccessor gitHub, IWorkerAccessor workers, FactoryOptions options, ILogger<FactoryManager> logger) : IFactoryManager
{
    private const string StatusMark = "<!-- factory:status -->";
    private readonly ConcurrentDictionary<int, Task> _running = new();
    private readonly FactoryLabels _labels = options.Labels;

    public int RunningCount => _running.Count;

    public IReadOnlyCollection<Task> RunningJobs => _running.Values.ToList();

    public async Task StartupAsync(CancellationToken ct)
    {
        foreach (var kind in JobKind.All)
            await gitHub.EnsureLabelAsync(_labels.Trigger(kind), kind.Color, kind.Description, ct);
        await gitHub.EnsureLabelAsync(_labels.InProgress, "FBCA04", "A Docker factory agent is working on this right now", ct);
        await gitHub.EnsureLabelAsync(_labels.Blocked, "B60205", "A Docker factory run failed here. Its comment says how to retry", ct);

        var removed = await workers.RemoveLeftoversAsync(ct);
        if (removed > 0) logger.LogWarning("Removed {Count} worker containers left from an earlier run", removed);

        foreach (var item in await gitHub.ListOpenAsync(_labels.InProgress, ct))
        {
            logger.LogWarning("#{Number} was in progress when the orchestrator last stopped; marking it blocked", item.Number);
            await BlockAsync(item.Number,
                "The Docker factory restarted while this was in progress, so that run was lost. " +
                "Re-add the trigger label to retry.", ct);
        }
    }

    public async Task<int> PollAsync(CancellationToken ct)
    {
        var started = 0;
        foreach (var kind in JobKind.All)
        {
            if (RunningCount >= options.MaxWorkers) break;

            var items = await gitHub.ListOpenAsync(_labels.Trigger(kind), ct);
            foreach (var item in items.Where(i => i.IsPullRequest == kind.OnPullRequests).OrderBy(i => i.Number))
            {
                if (RunningCount >= options.MaxWorkers) break;
                if (_running.ContainsKey(item.Number)) continue;

                await ClaimAsync(kind, item.Number, ct);
                Start(kind, item, NewJobId(), ct);
                started++;
            }
        }
        return started;
    }

    private async Task ClaimAsync(JobKind kind, int number, CancellationToken ct)
    {
        // The same transition the worker makes. Doing it here first means the
        // next poll cannot pick the issue up again while the container starts.
        await gitHub.RemoveLabelAsync(number, _labels.Trigger(kind), ct);
        await gitHub.RemoveLabelAsync(number, _labels.Blocked, ct);
        await gitHub.AddLabelAsync(number, _labels.InProgress, ct);
    }

    private void Start(JobKind kind, GitHubItem item, string jobId, CancellationToken ct)
    {
        logger.LogInformation("Job {JobId}: {Kind} #{Number} \"{Title}\"", jobId, kind.Name, item.Number, item.Title);
        // The job may not run before it is recorded, or its cleanup could run first.
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _running[item.Number] = RunJobAsync(kind, item.Number, jobId, go.Task, ct);
        go.SetResult();
    }

    private async Task RunJobAsync(JobKind kind, int number, string jobId, Task go, CancellationToken ct)
    {
        await go;
        try
        {
            WorkerResult result;
            try
            {
                result = await workers.RunAsync(Request(kind, number, jobId), ct);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Job {JobId}: the worker could not run", jobId);
                result = new WorkerResult(-1, Error: e.Message);
            }

            logger.Log(result.Succeeded ? LogLevel.Information : LogLevel.Warning,
                "Job {JobId}: worker ended with exit code {ExitCode}{Extra}", jobId, result.ExitCode,
                result.TimedOut ? " (timed out)" : result.Error is null ? "" : $" ({result.Error})");

            await ReconcileAsync(kind, number, jobId, result);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Job {JobId}: could not check #{Number} after the worker ended", jobId, number);
        }
        finally
        {
            _running.TryRemove(number, out _);
        }
    }

    /// <summary>
    /// A worker that finishes normally, pass or fail, takes in-progress off and
    /// comments itself. If the label is still there, the worker died first.
    /// </summary>
    private async Task ReconcileAsync(JobKind kind, int number, string jobId, WorkerResult result)
    {
        // Not the stopping token: this has to happen during shutdown too.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var labels = await gitHub.GetLabelsAsync(number, cts.Token);
        if (!labels.Contains(_labels.InProgress)) return;

        var why = result switch
        {
            { TimedOut: true } => $"it ran past the {options.JobTimeout.TotalMinutes:0}-minute limit and was stopped",
            { Error: { } error } => $"it ended early: {error}",
            _ => $"it exited with code {result.ExitCode} before reporting back",
        };
        await BlockAsync(number,
            $"Docker {kind.Name} job `{jobId}` failed: {why}. Log: {options.LogRefFor(jobId)}. " +
            $"Re-add `{_labels.Trigger(kind)}` to retry.", cts.Token);
    }

    private async Task BlockAsync(int number, string message, CancellationToken ct)
    {
        await gitHub.AddLabelAsync(number, _labels.Blocked, ct);
        await gitHub.CommentAsync(number, $"{message} {StatusMark}", ct);
        await gitHub.RemoveLabelAsync(number, _labels.InProgress, ct);
    }

    private WorkerRequest Request(JobKind kind, int number, string jobId) => new(
        jobId, kind.Name, [number.ToString()],
        new Dictionary<string, string>
        {
            ["GH_REPO"] = options.Repo,
            ["GH_TOKEN"] = options.GitHubToken,
            ["CLAUDE_CODE_OAUTH_TOKEN"] = options.ClaudeToken,
            ["JOB_ID"] = jobId,
            ["LABEL_PREFIX"] = options.LabelPrefix,
            ["LOG_REF"] = options.LogRefFor(jobId),
        });

    private static string NewJobId() => $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..4]}";
}
