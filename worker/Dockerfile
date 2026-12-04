# The worker: one throwaway container per factory job. It replaces the GitHub
# Actions runner, so it carries what those workflows installed with setup
# steps: .NET 10, Node 22, git, gh, jq and Claude Code.
#
# Build:  docker compose build worker
#   (or:  docker build --build-context certs=certs -t dockerfactory-worker worker)
# Run:    the orchestrator starts it. By hand, see readme.md.
FROM mcr.microsoft.com/dotnet/sdk:10.0

ARG NODE_MAJOR=22

# Extra root certificates from certs/ (see certs/README.md), first so that
# every download below already trusts them. Node keeps its own list, so it is
# pointed at the system one.
COPY --from=certs . /tmp/certs/
RUN find /tmp/certs -name '*.crt' -exec cp {} /usr/local/share/ca-certificates/ \; \
 && update-ca-certificates \
 && rm -rf /tmp/certs
ENV NODE_EXTRA_CA_CERTS=/etc/ssl/certs/ca-certificates.crt

RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates curl gnupg git jq \
 # Node.js
 && curl -fsSL https://deb.nodesource.com/setup_${NODE_MAJOR}.x | bash - \
 && apt-get install -y --no-install-recommends nodejs \
 # GitHub CLI
 && curl -fsSL https://cli.github.com/packages/githubcli-archive-keyring.gpg \
      -o /usr/share/keyrings/githubcli-archive-keyring.gpg \
 && echo "deb [arch=$(dpkg --print-architecture) signed-by=/usr/share/keyrings/githubcli-archive-keyring.gpg] https://cli.github.com/packages stable main" \
      > /etc/apt/sources.list.d/github-cli.list \
 && apt-get update \
 && apt-get install -y --no-install-recommends gh \
 && rm -rf /var/lib/apt/lists/*

RUN npm install -g @anthropic-ai/claude-code

# Claude Code refuses to skip its permission checks as root, and Sandcastle
# runs it that way. The .NET image ships a non-root user, `app`.
RUN mkdir -p /work /factory && chown app:app /work
COPY --chmod=755 lib.sh entrypoint.sh /factory/
COPY --chmod=755 jobs/ /factory/jobs/

USER app
ENV HOME=/home/app \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /work

ENTRYPOINT ["/factory/entrypoint.sh"]
