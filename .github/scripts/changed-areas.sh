#!/usr/bin/env bash
# Reads changed paths on stdin; writes dotnet=<bool> and web=<bool> lines for $GITHUB_OUTPUT.
set -euo pipefail

dotnet=false
web=false

while IFS= read -r path; do
  case "$path" in
    .github/workflows/pr.yml | .github/scripts/changed-areas.sh)
      dotnet=true
      web=true
      ;;
    apps/api/* | Directory.* | global.json | Demo.slnx | .editorconfig)
      dotnet=true
      ;;
    apps/landing/* | apps/storefront/* | apps/backoffice/* | apps/admin/* | packages/* | e2e/* | \
      package.json | pnpm-* | .nvmrc | eslint.config.js | prettier.config.js | .prettierignore)
      web=true
      ;;
  esac
done

echo "dotnet=$dotnet"
echo "web=$web"
