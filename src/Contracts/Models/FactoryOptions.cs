namespace DockerFactory.Contracts.Models;

/// <summary>Everything the factory is told from outside. See .env.example.</summary>
public sealed class FactoryOptions
{
    /// <summary>owner/repo to watch. From GH_REPO.</summary>
    public string Repo { get; set; } = "";

    /// <summary>A GitHub token with repo access. From GH_TOKEN. Workers get it under the same name.</summary>
    public string GitHubToken { get; set; } = "";

    /// <summary>The agents' Claude login. From CLAUDE_CODE_OAUTH_TOKEN. Only workers use it.</summary>
    public string ClaudeToken { get; set; } = "";

    /// <summary>Labels are "&lt;prefix&gt;:implement" and so on, apart from the Actions factory's "agent:*".</summary>
    public string LabelPrefix { get; set; } = "docker";

    public int MaxWorkers { get; set; } = 2;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(60);

    public TimeSpan JobTimeout { get; set; } = TimeSpan.FromMinutes(45);

    public string WorkerImage { get; set; } = "dockerfactory-worker";

    /// <summary>Where the orchestrator writes each job's log, as it sees the path.</summary>
    public string LogDirectory { get; set; } = "factory-logs";

    /// <summary>How a person on the host finds that folder. Goes into GitHub comments.</summary>
    public string HostLogDirectory { get; set; } = "factory-logs";

    /// <summary>Docker endpoint, such as unix:///var/run/docker.sock. Empty means the platform default.</summary>
    public string? DockerEndpoint { get; set; }

    public FactoryLabels Labels => new(LabelPrefix);

    public string LogRefFor(string jobId) => $"`{HostLogDirectory}/{jobId}.log` on the factory host";

    public IEnumerable<string> Problems()
    {
        if (string.IsNullOrWhiteSpace(Repo) || !Repo.Contains('/')) yield return "GH_REPO must be set to owner/repo.";
        if (string.IsNullOrWhiteSpace(GitHubToken)) yield return "GH_TOKEN must be set.";
        if (string.IsNullOrWhiteSpace(ClaudeToken)) yield return "CLAUDE_CODE_OAUTH_TOKEN must be set.";
        if (MaxWorkers < 1) yield return "Factory__MaxWorkers must be at least 1.";
        if (PollInterval < TimeSpan.FromSeconds(10)) yield return "Factory__PollInterval must be at least 10 seconds.";
    }
}

public sealed record FactoryLabels(string Prefix)
{
    public string InProgress => $"{Prefix}:in-progress";
    public string Blocked => $"{Prefix}:blocked";
    public string Trigger(JobKind kind) => $"{Prefix}:{kind.Name}";
}
