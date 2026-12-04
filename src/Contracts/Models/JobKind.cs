namespace DockerFactory.Contracts.Models;

/// <summary>
/// One kind of factory job. <see cref="Name"/> is both the label suffix
/// (docker:implement) and the worker's job script (worker/jobs/implement.sh).
/// </summary>
public sealed record JobKind(string Name, bool OnPullRequests, string Description, string Color)
{
    public static readonly JobKind Implement = new(
        "implement", OnPullRequests: false,
        "Docker factory: build this ticket and open a draft pull request", "1D76DB");

    // explore, implement-spec and review come later, one at a time.
    public static readonly IReadOnlyList<JobKind> All = [Implement];
}
