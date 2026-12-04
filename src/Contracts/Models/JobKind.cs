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

    public static readonly JobKind Review = new(
        "review", OnPullRequests: true,
        "Docker factory: review this pull request, fix what it can and comment on the rest", "5319E7");

    // explore and implement-spec come later, one at a time.
    public static readonly IReadOnlyList<JobKind> All = [Implement, Review];
}
