using System.Collections.Concurrent;
using DockerFactory.Contracts.Accessors;
using DockerFactory.Contracts.Models;

namespace DockerFactory.Managers.Tests;

/// <summary>Issues and their labels and comments, in memory.</summary>
public sealed class FakeGitHub : IGitHubAccessor
{
    private readonly ConcurrentDictionary<int, (string Title, bool IsPr, HashSet<string> Labels)> _items = new();
    public ConcurrentQueue<(int Number, string Body)> Comments { get; } = new();
    public ConcurrentBag<string> CreatedLabels { get; } = [];

    public void AddIssue(int number, params string[] labels) => _items[number] = ($"Issue {number}", false, [.. labels]);
    public void AddPullRequest(int number, params string[] labels) => _items[number] = ($"PR {number}", true, [.. labels]);

    public IReadOnlyCollection<string> LabelsOf(int number)
    {
        lock (_items[number].Labels) return _items[number].Labels.ToList();
    }

    public IReadOnlyList<string> CommentsOn(int number) => Comments.Where(c => c.Number == number).Select(c => c.Body).ToList();

    public Task<IReadOnlyList<GitHubItem>> ListOpenAsync(string label, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GitHubItem>>(_items
            .Where(kv => LabelsOf(kv.Key).Contains(label))
            .Select(kv => new GitHubItem(kv.Key, kv.Value.Title, kv.Value.IsPr, LabelsOf(kv.Key).ToList()))
            .ToList());

    public Task<IReadOnlyList<string>> GetLabelsAsync(int number, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(LabelsOf(number).ToList());

    public Task AddLabelAsync(int number, string label, CancellationToken ct)
    {
        lock (_items[number].Labels) _items[number].Labels.Add(label);
        return Task.CompletedTask;
    }

    public Task RemoveLabelAsync(int number, string label, CancellationToken ct)
    {
        lock (_items[number].Labels) _items[number].Labels.Remove(label);
        return Task.CompletedTask;
    }

    public Task EnsureLabelAsync(string name, string color, string description, CancellationToken ct)
    {
        CreatedLabels.Add(name);
        return Task.CompletedTask;
    }

    public Task CommentAsync(int number, string body, CancellationToken ct)
    {
        Comments.Enqueue((number, body));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Workers that run until the test finishes them. <see cref="Finish"/> can
/// first play the part of the job script's own cleanup, or skip it to act as
/// a worker that died.
/// </summary>
public sealed class FakeWorkers(FakeGitHub gitHub) : IWorkerAccessor
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<WorkerResult>> _jobs = new();
    public ConcurrentQueue<WorkerRequest> Started { get; } = new();
    public int Leftovers { get; set; }

    public Task<WorkerResult> RunAsync(WorkerRequest request, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<WorkerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _jobs[request.JobId] = tcs;
        Started.Enqueue(request);
        return tcs.Task;
    }

    public Task<int> RemoveLeftoversAsync(CancellationToken ct) => Task.FromResult(Leftovers);

    /// <summary>The request for <paramref name="issue"/>, waiting briefly: jobs start on a continuation.</summary>
    public WorkerRequest For(int issue)
    {
        for (var i = 0; i < 250; i++)
        {
            var match = Started.SingleOrDefault(r => r.Args[0] == issue.ToString());
            if (match is not null && _jobs.ContainsKey(match.JobId)) return match;
            Thread.Sleep(20);
        }
        throw new InvalidOperationException($"No worker started for #{issue}.");
    }

    /// <summary>Ends the worker for <paramref name="issue"/>. If it reports back, it removes in-progress itself, as implement.sh does.</summary>
    public void Finish(int issue, WorkerResult result, bool reportsBack)
    {
        if (reportsBack) gitHub.RemoveLabelAsync(issue, "docker:in-progress", default).Wait();
        _jobs[For(issue).JobId].SetResult(result);
    }

    public void Throw(int issue, Exception e) => _jobs[For(issue).JobId].SetException(e);
}
