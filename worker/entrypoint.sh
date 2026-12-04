#!/usr/bin/env bash
# Usage: entrypoint.sh <job> [args]
# Runs one job from /factory/jobs and exits. The container ends with it.
set -euo pipefail

job="${1:-}"
if [ -z "$job" ] || [ ! -x "/factory/jobs/${job}.sh" ]; then
  echo "Usage: <job> [args]. Jobs:" >&2
  ls /factory/jobs | sed 's/\.sh$//' >&2
  exit 64
fi
shift
exec "/factory/jobs/${job}.sh" "$@"
