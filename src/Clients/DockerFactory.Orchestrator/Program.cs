using DockerFactory.Accessors;
using DockerFactory.Contracts.Models;
using DockerFactory.Managers;
using DockerFactory.Orchestrator;

var builder = Host.CreateApplicationBuilder(args);

// The secrets keep the names the Actions factory uses; tuning goes under Factory__*.
var options = new FactoryOptions();
builder.Configuration.GetSection("Factory").Bind(options);
options.Repo = builder.Configuration["GH_REPO"] ?? options.Repo;
options.GitHubToken = builder.Configuration["FACTORY_PAT"] ?? options.GitHubToken;
options.ClaudeToken = builder.Configuration["CLAUDE_CODE_OAUTH_TOKEN"] ?? options.ClaudeToken;

var problems = options.Problems().ToList();
if (problems.Count > 0)
{
    Console.Error.WriteLine("The orchestrator is not configured:");
    problems.ForEach(p => Console.Error.WriteLine($"  - {p}"));
    return 1;
}

builder.Services.AddSingleton(options);
builder.Services.AddFactoryAccessors();
builder.Services.AddFactoryManagers();
builder.Services.AddHostedService<OrchestratorService>();
// Room to stop the containers and report back before the process is killed.
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(60));

await builder.Build().RunAsync();
return 0;
