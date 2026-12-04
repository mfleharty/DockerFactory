using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DockerFactory.Contracts.Accessors;
using DockerFactory.Contracts.Models;

namespace DockerFactory.Accessors.GitHub;

/// <summary>The GitHub REST API over plain HttpClient, authenticated with the factory PAT.</summary>
public sealed class GitHubAccessor : IGitHubAccessor
{
    private readonly HttpClient _http;
    private readonly string _repo;

    public GitHubAccessor(HttpClient http, FactoryOptions options)
    {
        _http = http;
        _repo = options.Repo;
        _http.BaseAddress = new Uri("https://api.github.com/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.GitHubToken);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("dockerfactory-orchestrator");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    public async Task<IReadOnlyList<GitHubItem>> ListOpenAsync(string label, CancellationToken ct)
    {
        // One page of 100 is plenty for a demo backlog.
        var url = $"repos/{_repo}/issues?state=open&per_page=100&labels={Uri.EscapeDataString(label)}";
        using var doc = await GetJsonAsync(url, ct);
        return doc.RootElement.EnumerateArray().Select(e => new GitHubItem(
            e.GetProperty("number").GetInt32(),
            e.GetProperty("title").GetString() ?? "",
            e.TryGetProperty("pull_request", out _),
            LabelNames(e.GetProperty("labels")))).ToList();
    }

    public async Task<IReadOnlyList<string>> GetLabelsAsync(int number, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"repos/{_repo}/issues/{number}/labels?per_page=100", ct);
        return LabelNames(doc.RootElement);
    }

    public async Task AddLabelAsync(int number, string label, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync($"repos/{_repo}/issues/{number}/labels", new { labels = new[] { label } }, ct);
        await EnsureOkAsync(response, ct);
    }

    public async Task RemoveLabelAsync(int number, string label, CancellationToken ct)
    {
        using var response = await _http.DeleteAsync($"repos/{_repo}/issues/{number}/labels/{Uri.EscapeDataString(label)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return;
        await EnsureOkAsync(response, ct);
    }

    public async Task EnsureLabelAsync(string name, string color, string description, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync($"repos/{_repo}/labels", new { name, color, description }, ct);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity) return; // already exists
        await EnsureOkAsync(response, ct);
    }

    public async Task CommentAsync(int number, string body, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync($"repos/{_repo}/issues/{number}/comments", new { body }, ct);
        await EnsureOkAsync(response, ct);
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await _http.GetAsync(url, ct);
        await EnsureOkAsync(response, ct);
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private static IReadOnlyList<string> LabelNames(JsonElement labels) =>
        labels.EnumerateArray().Select(l => l.GetProperty("name").GetString() ?? "").ToList();

    private static async Task EnsureOkAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(ct);
        throw new HttpRequestException(
            $"GitHub {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} answered {(int)response.StatusCode}: {body}",
            null, response.StatusCode);
    }
}
