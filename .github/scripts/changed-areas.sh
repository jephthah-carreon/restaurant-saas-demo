#!/usr/bin/env bash
# Reads NUL-separated changed paths on stdin (git diff --name-only --no-renames -z) and the base commit as $1;
# writes dotnet=<bool>, web=<bool>, e2e=<bool> and pnpm-filter=<filter> lines for $GITHUB_OUTPUT.
set -euo pipefail

base="$1"
dotnet=false
web=false
e2e=false
all_packages=false

while IFS= read -r -d '' path; do
  case "$path" in
    .github/workflows/pr.yml | .github/scripts/changed-areas*.sh)
      dotnet=true
      web=true
      e2e=true
      all_packages=true
      ;;
  esac

  case "$path" in
    apps/api/* | Directory.* | global.json | Demo.slnx | dotnet-tools.json | .dockerignore | .editorconfig | docker-compose.yml | \
      deploy/docker-compose.static.yml | load/docker-compose.load.yml | db/* | docs/diagrams/c1-erd.md | deploy/media/* | CREDITS.md | e2e/fixtures/smoke-tenants.sql)
      dotnet=true
      ;;
  esac

  case "$path" in
    apps/api/openapi/*)
      web=true
      ;;
    package.json | pnpm-* | .nvmrc | eslint.config.js | prettier.config.js | .prettierignore | tsconfig*.json)
      web=true
      all_packages=true
      ;;
    apps/landing/* | apps/storefront/* | apps/backoffice/* | apps/admin/* | packages/* | e2e/* | .editorconfig | \
      *.md | *.yml | *.yaml | *.json | *.jsonc | *.js | *.mjs | *.cjs | *.jsx | *.ts | *.mts | *.cts | *.tsx | \
      *.css | *.html)
      web=true
      ;;
  esac

  case "$path" in
    apps/landing/* | apps/storefront/* | apps/backoffice/* | apps/admin/* | packages/* | e2e/* | \
      deploy/caddy/* | deploy/media/* | deploy/docker-compose.static.yml | docker-compose.yml | apps/api/* | db/* | \
      Directory.* | global.json | dotnet-tools.json | .editorconfig | .dockerignore | \
      package.json | pnpm-* | .nvmrc | tsconfig*.json)
      e2e=true
      ;;
  esac
done

echo "dotnet=$dotnet"
echo "web=$web"
echo "e2e=$e2e"
if [[ "$all_packages" == true ]]; then
  echo 'pnpm-filter=!{.}'
else
  echo "pnpm-filter=...[$base]"
fi
