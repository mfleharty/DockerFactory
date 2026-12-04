# DockerFactory

A software factory that runs on your own machine instead of GitHub Actions.
An orchestrator polls a repository's issues for `docker:*` labels and runs
each job in a throwaway worker container, which is removed when the job ends.

It drives the agents that live in the watched repository
(`.sandcastle/agent-workflows/` in Shelfie). It does not contain any agent
prompts itself.

```text
orchestrator container (DockerFactory.Orchestrator, a worker service)
  every 60s: find open issues labelled docker:implement, pull requests labelled docker:review
  claim:     docker:<job> -> docker:in-progress
  run:       a dockerfactory-worker container (at most 2 at once, 1 per issue)
  after:     save the log to factory-logs/<job>.log, remove the container
             if the worker died without reporting back: docker:blocked + a comment

worker container (one per job)
  /factory/jobs/implement.sh <issue>
    clone the repo, npm ci, dotnet restore
    write /tmp/ticket.md, run .sandcastle/agent-workflows/implement/implement.ts
    check it committed, push docker/issue-<n>-<job>, open a draft pull request
    comment on the issue, remove docker:in-progress (docker:blocked on failure)

  /factory/jobs/review.sh <pull request>
    clone the PR's branch, write /tmp/review-spec.md from the ticket it closes
    run .sandcastle/agent-workflows/review/review.ts (it fixes what it can, as commits)
    push the fixes (never forced; a new branch and draft PR if the branch moved)
    post the verdict and inline comments, mark the PR ready
```

## Structure

| Folder | Holds |
| --- | --- |
| `src/Clients/DockerFactory.Orchestrator` | Worker service. `OrchestratorService` is the polling loop. Holds the tokens and the Docker socket. |
| `src/Clients/DockerFactory.API` | Runs separately. Only `/health` and `/swagger` today; the planned home for factory stats. Holds no tokens. |
| `src/Managers` | `FactoryManager`: every decision. What to claim, the parallel limit, cleaning up after a dead worker. |
| `src/Engines` | Empty. |
| `src/Accessors` | `GitHubAccessor` (GitHub REST) and `DockerWorkerAccessor` (start, wait for, log and remove a container). |
| `src/Contracts` | Models (`FactoryOptions`, `JobKind`, `WorkerRequest`...) and the Accessor and Manager interfaces. |
| `src/Utilities` | Empty. |
| `tests` | Managers tests (with fake Accessors) and an Accessors test that runs a real container. |
| `worker/` | The worker image. `jobs/implement.sh` and `jobs/review.sh` are the ports of Shelfie's `agent-implement.yml` and `agent-review.yml`; `lib.sh` has the shared helpers. |

## Labels

These are kept apart from the Actions factory's `agent:*` labels, so the two
factories never pick up the same job.

| Label | Meaning |
| --- | --- |
| `docker:implement` | Build this ticket and open a draft pull request. |
| `docker:review` | Review this pull request: fix what it can, comment on the rest, mark it ready. Added by hand; nothing adds it automatically. |
| `docker:in-progress` | A worker has it now. |
| `docker:blocked` | The last run failed. Its comment says why and how to retry. |

The orchestrator creates them when it starts. `explore` and `implement-spec`
are not ported yet.

## Setup

1. Docker Desktop, running Linux containers.
2. Copy `.env.example` to `.env`. Fill in `GH_TOKEN` (the output of
   `gh auth token`, or a fine-grained PAT with Issues, Pull requests and
   Contents read/write on the repository) and `CLAUDE_CODE_OAUTH_TOKEN` (from
   `claude setup-token`). No quotes around the values: `docker run --env-file`
   keeps them as part of the value.
3. On a company network that inspects HTTPS (the symptom is
   `certificate signed by unknown authority` from inside a container), export
   its root certificate into `certs/` first. See `certs/README.md`:

   ```powershell
   ./scripts/Export-RootCertificate.ps1 -Match Aurascape
   ```

4. Build the images (orchestrator, API and worker):

   ```sh
   docker compose build orchestrator api worker
   ```

## Run

```sh
docker compose up
```

This starts the orchestrator and the API. Worker containers come and go as
the orchestrator starts jobs.

Then put `docker:implement` on an issue. Within a minute the issue gets
`docker:in-progress`. `docker ps` shows a `dockerfactory-<job>` container,
and the job log is written to `factory-logs/`. When the job ends, the
container is removed and the issue has a comment and a draft pull request.
The API answers at `http://localhost:5129/health` and `/swagger`.

Ctrl+C stops the orchestrator. It stops any running workers first, and their
issues are marked `docker:blocked`.

### One job by hand, without the orchestrator

```sh
docker run --rm --env-file .env dockerfactory-worker implement 12
```

The worker does its own label changes and comments, so this behaves the same
as a run started by the orchestrator. Only the log goes to your terminal
instead of a file.

## Develop

```sh
dotnet build DockerFactory.sln
dotnet test DockerFactory.sln                             # needs Docker and the worker image
dotnet test DockerFactory.sln --filter Category!=Docker   # without Docker
```

Locally, packages come from your usual NuGet sources, including the company
feed when you are on VPN. The orchestrator image build does not see your NuGet
settings, so it restores from nuget.org. Every package used here is public.

## Things to know

- **The Docker socket.** The orchestrator holds the Docker socket, so it
  controls Docker on this machine. That is fine for a local demo, but not
  for a shared server.
- **The agent's permissions.** Workers run Claude Code with its permission
  checks skipped, as the Actions runner did. The container is the only
  boundary, which is why no host folder is mounted into it.
- **The PAT.** The PAT is in the worker's environment for `gh` and `git push`,
  but the agent process runs without it (`env -u GH_TOKEN`). It is passed
  to git as a header and never written to `.git/config`.
