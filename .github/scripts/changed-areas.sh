#!/usr/bin/env bash
# Reads NUL-separated changed paths on stdin (git diff --name-only --no-renames -z) and the base commit as $1;
# writes dotnet=<bool>, web=<bool> and pnpm-filter=<filter> lines for $GITHUB_OUTPUT.
set -euo pipefail

base="$1"
dotnet=false
web=false
all_packages=false

while IFS= read -r -d '' path; do
  case "$path" in
    .github/workflows/pr.yml | .github/scripts/changed-areas*.sh)
      dotnet=true
      web=true
      all_packages=true
      ;;
  esac

  case "$path" in
    apps/api/* | Directory.* | global.json | Demo.slnx | .editorconfig | docker-compose.yml)
      dotnet=true
      ;;
  esac

  case "$path" in
    apps/api/openapi/*) ;;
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
done

echo "dotnet=$dotnet"
echo "web=$web"
if [[ "$all_packages" == true ]]; then
  echo 'pnpm-filter=!{.}'
else
  echo "pnpm-filter=...[$base]"
fi
