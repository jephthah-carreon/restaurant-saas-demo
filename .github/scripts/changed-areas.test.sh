#!/usr/bin/env bash
# Runs changed-areas.sh against fixed lists of changed paths.
set -euo pipefail

script="$(dirname "$0")/changed-areas.sh"
failures=0

expect() {
  local name="$1" want="$2"
  shift 2
  local got
  got="$(printf '%s\0' "$@" | bash "$script" BASE | tr '\n' ' ')"
  if [[ "$got" == "$want " ]]; then
    echo "ok   $name"
  else
    echo "FAIL $name: want [$want] got [$got]"
    failures=$((failures + 1))
  fi
}

expect "api only" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" apps/api/src/Demo.Api/Program.cs
expect "api json" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" apps/api/src/Demo.Api/appsettings.json
expect "openapi document (api-client check)" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" apps/api/openapi/openapi_storefront.json
expect "web app" "dotnet=false web=true e2e=true pnpm-filter=...[BASE]" e2e/playwright.config.ts
expect "both" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" apps/api/src/Demo.Api/Program.cs e2e/playwright.config.ts
expect "docs" "dotnet=false web=true e2e=false pnpm-filter=...[BASE]" docs/agent-checks.md
expect "generated erd (ErdTests)" "dotnet=true web=true e2e=false pnpm-filter=...[BASE]" docs/diagrams/c1-erd.md
expect "root js config" "dotnet=false web=true e2e=false pnpm-filter=...[BASE]" lefthook.yml commitlint.config.mjs
expect "dotnet tools" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" dotnet-tools.json
expect "editorconfig" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" .editorconfig
expect "dockerignore" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" .dockerignore
expect "package versions" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" Directory.Packages.props
expect "build props" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" Directory.Build.props
expect "sdk pin" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" global.json
expect "solution" "dotnet=true web=false e2e=false pnpm-filter=...[BASE]" Demo.slnx
expect "compose" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" docker-compose.yml
expect "lockfile" "dotnet=false web=true e2e=true pnpm-filter=!{.}" pnpm-lock.yaml
expect "root package.json" "dotnet=false web=true e2e=true pnpm-filter=!{.}" package.json
expect "rename out of api" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" apps/api/src/Demo.Platform/Json/JsonDefaults.cs tools/JsonDefaults.cs
expect "path with spaces" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" "apps/api/src/Demo.Api/a b.cs"
expect "workflow" "dotnet=true web=true e2e=true pnpm-filter=!{.}" .github/workflows/pr.yml
expect "caddyfile" "dotnet=false web=false e2e=true pnpm-filter=...[BASE]" deploy/caddy/Caddyfile
expect "caddy snippet" "dotnet=false web=false e2e=true pnpm-filter=...[BASE]" deploy/caddy/apps-static.caddy
expect "load override (ComposeFileTests)" "dotnet=true web=true e2e=false pnpm-filter=...[BASE]" load/docker-compose.load.yml
expect "static override (ComposeFileTests)" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" deploy/docker-compose.static.yml
expect "preset image (PresetImagesTests, served in E2E)" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" deploy/media/presets/v1/burger.svg
expect "image credits (PresetImagesTests)" "dotnet=true web=true e2e=false pnpm-filter=...[BASE]" CREDITS.md
expect "app source" "dotnet=false web=true e2e=true pnpm-filter=...[BASE]" apps/storefront/src/routes/index.tsx
expect "deploy readme" "dotnet=false web=true e2e=false pnpm-filter=...[BASE]" deploy/README.md
expect "smoke tenants (DemoSeedTests)" "dotnet=true web=true e2e=true pnpm-filter=...[BASE]" e2e/fixtures/smoke-tenants.sql
expect "db script (provision.sql runs in the .NET tests)" "dotnet=true web=false e2e=true pnpm-filter=...[BASE]" db/provision.sql

empty="$(printf '' | bash "$script" BASE | tr '\n' ' ')"
if [[ "$empty" == "dotnet=false web=false e2e=false pnpm-filter=...[BASE] " ]]; then
  echo "ok   no changes"
else
  echo "FAIL no changes: got [$empty]"
  failures=$((failures + 1))
fi

exit $((failures > 0))
