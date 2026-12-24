# packages

Shared frontend packages: `ui/` (components and theme), `api-client/` (generated from the OpenAPI documents) and `config/` (tsconfig, ESLint, Prettier, Tailwind and Vite presets).

Each package exports one entry per module (`@demo/ui/button`, `@demo/api-client/storefront`), with no index barrel. `ui` and `api-client` ship TypeScript source that the apps compile.

## ui

- `@demo/ui/theme.css`: the colour tokens (`background`, `foreground`, `primary`, `secondary` and `muted`, each with a `-foreground`, plus `border` and `ring`) on top of `@demo/config/tailwind/theme.css`. Each app's `styles.css` imports it after `tailwindcss`. It also tells Tailwind to scan the package, so component classes reach every app's CSS.
- `@demo/ui/button`: `Button` on Base UI. Pick a look with `variant` (`primary`, the default, `secondary` or `ghost`). It renders `<button type="button">` and takes `ref` as a plain prop. `className` is for layout (width, margin): it is appended, not merged, so it can't reliably override a variant's colours.
- `@demo/ui/lib/realtime/*`: `live-connection` keeps one SignalR connection open and opens it again when it is lost, and `when-loaded` waits with it until the page is there. Only these files and each app's `src/lib/realtime` may import SignalR.

`packages/ui` never imports app code; ESLint's boundaries rule enforces it.

## api-client

One typed client per API document, built on openapi-fetch: `createStorefrontClient()`, `createBackofficeClient()` and `createPlatformClient()`. Paths carry their full `/api/...` prefix, and the base URL defaults to the page's origin.

The types in `src/generated/` come from `apps/api/openapi/*.json`, which the API build writes. After an API change, from the repo root:

```bash
pnpm api-client:generate
```

`pnpm api-client:check` fails while the committed types don't match the documents. CI runs it in the web job, which an OpenAPI document change triggers.
