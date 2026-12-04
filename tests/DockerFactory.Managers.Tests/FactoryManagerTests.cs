using DockerFactory.Contracts.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockerFactory.Managers.Tests;

public class FactoryManagerTests
{
    private const string Implement = "docker:implement";
    private const string Review = "docker:review";
    private const string InProgress = "docker:in-progress";
    private const string Blocked = "docker:blocked";

    private readonly FakeGitHub _gitHub = new();
    private readonly FakeWorkers _workers;
    private readonly FactoryOptions _options = new()
    {
        Repo = "owner/repo", GitHubToken = "pat", ClaudeToken = "claude", MaxWorkers = 2,
    };
    private readonly FactoryManager _factory;

    public FactoryManagerTests()
    {
        _workers = new FakeWorkers(_gitHub);
        _factory = new FactoryManager(_gitHub, _workers, _options, NullLogger<FactoryManager>.Instance);
    }

    private async Task DrainAsync() => await Task.WhenAll(_factory.RunningJobs).WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task A_labelled_issue_is_claimed_and_given_a_worker()
    {
        _gitHub.AddIssue(12, Implement, Blocked, "backlog");

        Assert.Equal(1, await _factory.PollAsync(default));

        Assert.Equal(["backlog", InProgress], _gitHub.LabelsOf(12).Order());
        var request = _workers.For(12);
        Assert.Equal("implement", request.Job);
        Assert.Equal(["12"], request.Args);
        Assert.Equal("owner/repo", request.Env["GH_REPO"]);
        Assert.Equal("pat", request.Env["GH_TOKEN"]);
        Assert.Equal("claude", request.Env["CLAUDE_CODE_OAUTH_TOKEN"]);
        Assert.Equal("docker", request.Env["LABEL_PREFIX"]);
        Assert.Equal(request.JobId, request.Env["JOB_ID"]);
        Assert.Contains(request.JobId, request.Env["LOG_REF"]);
    }

    [Fact]
    public async Task Issues_without_the_trigger_label_are_left_alone()
    {
        _gitHub.AddIssue(1, "agent:implement");
        _gitHub.AddIssue(2, "backlog");

        Assert.Equal(0, await _factory.PollAsync(default));
        Assert.Empty(_workers.Started);
    }

    [Fact]
    public async Task A_pull_request_with_the_implement_label_is_not_implemented()
    {
        _gitHub.AddPullRequest(20, Implement);

        Assert.Equal(0, await _factory.PollAsync(default));
        Assert.Contains(Implement, _gitHub.LabelsOf(20));
    }

    [Fact]
    public async Task No_more_than_MaxWorkers_run_at_once_and_the_rest_wait_their_turn()
    {
        _gitHub.AddIssue(3, Implement);
        _gitHub.AddIssue(1, Implement);
        _gitHub.AddIssue(2, Implement);

        Assert.Equal(2, await _factory.PollAsync(default));
        _workers.For(1);
        _workers.For(2);
        Assert.Equal(["1", "2"], _workers.Started.Select(r => r.Args[0]).Order());
        Assert.Contains(Implement, _gitHub.LabelsOf(3)); // not claimed yet

        Assert.Equal(0, await _factory.PollAsync(default));

        _workers.Finish(1, new WorkerResult(0), reportsBack: true);
        await WaitUntilAsync(() => _factory.RunningCount == 1);

        Assert.Equal(1, await _factory.PollAsync(default));
        Assert.Equal(InProgress, Assert.Single(_gitHub.LabelsOf(3)));
    }

    [Fact]
    public async Task Relabelling_an_issue_while_its_worker_runs_does_not_start_a_second()
    {
        _gitHub.AddIssue(5, Implement);
        await _factory.PollAsync(default);

        _workers.For(5);

        await _gitHub.AddLabelAsync(5, Implement, default);
        Assert.Equal(0, await _factory.PollAsync(default));
        Assert.Single(_workers.Started);
    }

    [Fact]
    public async Task A_worker_that_reports_back_gets_no_extra_comment()
    {
        _gitHub.AddIssue(7, Implement);
        await _factory.PollAsync(default);

        _workers.Finish(7, new WorkerResult(1), reportsBack: true); // failed, but said so itself
        await DrainAsync();

        Assert.Empty(_gitHub.CommentsOn(7));
        Assert.Equal(0, _factory.RunningCount);
    }

    [Fact]
    public async Task A_worker_that_dies_without_reporting_back_is_reported_and_blocked()
    {
        _gitHub.AddIssue(8, Implement);
        await _factory.PollAsync(default);
        var jobId = _workers.For(8).JobId;

        _workers.Finish(8, new WorkerResult(137), reportsBack: false);
        await DrainAsync();

        Assert.Equal([Blocked], _gitHub.LabelsOf(8));
        var comment = Assert.Single(_gitHub.CommentsOn(8));
        Assert.Contains(jobId, comment);
        Assert.Contains("code 137", comment);
        Assert.Contains($"Re-add `{Implement}`", comment);
        Assert.EndsWith("<!-- factory:status -->", comment);
    }

    [Fact]
    public async Task A_timed_out_worker_is_reported_as_timed_out()
    {
        _gitHub.AddIssue(9, Implement);
        await _factory.PollAsync(default);

        _workers.Finish(9, new WorkerResult(-1, TimedOut: true), reportsBack: false);
        await DrainAsync();

        Assert.Contains("45-minute limit", Assert.Single(_gitHub.CommentsOn(9)));
    }

    [Fact]
    public async Task A_worker_that_cannot_start_is_reported_and_frees_its_slot()
    {
        _gitHub.AddIssue(10, Implement);
        await _factory.PollAsync(default);

        _workers.Throw(10, new InvalidOperationException("No such image: dockerfactory-worker"));
        await DrainAsync();

        Assert.Contains("No such image", Assert.Single(_gitHub.CommentsOn(10)));
        Assert.Equal([Blocked], _gitHub.LabelsOf(10));
        Assert.Equal(0, _factory.RunningCount);
    }

    [Fact]
    public async Task Startup_creates_the_labels()
    {
        await _factory.StartupAsync(default);
        Assert.Equal([Blocked, Implement, InProgress, Review], _gitHub.CreatedLabels.Order());
    }

    [Fact]
    public async Task A_pull_request_with_the_review_label_gets_a_review_worker()
    {
        _gitHub.AddPullRequest(20, Review);

        Assert.Equal(1, await _factory.PollAsync(default));

        Assert.Equal([InProgress], _gitHub.LabelsOf(20));
        var request = _workers.For(20);
        Assert.Equal("review", request.Job);
        Assert.Equal(["20"], request.Args);
    }

    [Fact]
    public async Task An_issue_with_the_review_label_is_not_reviewed()
    {
        _gitHub.AddIssue(21, Review);

        Assert.Equal(0, await _factory.PollAsync(default));
        Assert.Contains(Review, _gitHub.LabelsOf(21));
    }

    [Fact]
    public async Task A_review_that_dies_says_how_to_retry_the_review()
    {
        _gitHub.AddPullRequest(22, Review);
        await _factory.PollAsync(default);

        _workers.Finish(22, new WorkerResult(137), reportsBack: false);
        await DrainAsync();

        Assert.Contains($"Re-add `{Review}`", Assert.Single(_gitHub.CommentsOn(22)));
    }

    [Fact]
    public async Task Startup_blocks_issues_a_previous_orchestrator_left_in_progress()
    {
        _gitHub.AddIssue(11, InProgress);
        _gitHub.AddIssue(12, Implement);

        await _factory.StartupAsync(default);

        Assert.Equal([Blocked], _gitHub.LabelsOf(11));
        Assert.Contains("restarted", Assert.Single(_gitHub.CommentsOn(11)));
        Assert.Equal([Implement], _gitHub.LabelsOf(12));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition());
    }
}
