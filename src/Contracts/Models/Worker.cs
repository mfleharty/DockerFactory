namespace DockerFactory.Contracts.Models;

/// <summary>One job for one worker container: <c>entrypoint.sh &lt;Job&gt; &lt;Args...&gt;</c>.</summary>
public sealed record WorkerRequest(string JobId, string Job, IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Env);

/// <summary>How the container ended. <see cref="Error"/> is set when it never ran or was stopped.</summary>
public sealed record WorkerResult(long ExitCode, bool TimedOut = false, string? Error = null)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut && Error is null;
}
