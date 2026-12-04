using DockerFactory.Contracts.Models;

namespace DockerFactory.Contracts.Accessors;

/// <summary>The few GitHub calls the orchestrator makes. Workers make the rest with gh.</summary>
public interface IGitHubAccessor
{
    Task<IReadOnlyList<GitHubItem>> ListOpenAsync(string label, CancellationToken ct);
    Task<IReadOnlyList<string>> GetLabelsAsync(int number, CancellationToken ct);
    Task AddLabelAsync(int number, string label, CancellationToken ct);

    /// <summary>Does nothing if the label is not there.</summary>
    Task RemoveLabelAsync(int number, string label, CancellationToken ct);

    /// <summary>Creates the label unless it already exists.</summary>
    Task EnsureLabelAsync(string name, string color, string description, CancellationToken ct);

    Task CommentAsync(int number, string body, CancellationToken ct);
}
