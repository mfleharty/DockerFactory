namespace DockerFactory.Contracts.Models;

/// <summary>An open issue or pull request (GitHub lists both as issues).</summary>
public sealed record GitHubItem(int Number, string Title, bool IsPullRequest, IReadOnlyList<string> Labels);
