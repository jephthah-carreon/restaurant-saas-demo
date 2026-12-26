# D1 SPA structure

How a React app is organised and how it talks to the API. The browser only shows prices and permissions; the server decides them. `packages/ui` defines what each provider exposes (its state, its actions, and extra details such as loading), and each app supplies the data behind it, so the data source can be swapped (D22.1).

**Decisions:** D14.1, D22.1, D22.2, D8.3, D20.1
**Key:** blue = app code · yellow = shared packages · grey = the API

```mermaid
flowchart TB
    classDef app fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef pkg fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef ext fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    routes[Routes<br/>TanStack Router, file-based,<br/>beforeLoad permission guards]:::app
    features[Feature folders<br/>orders, menus, stores, staff, ...]:::app
    queries[TanStack Query<br/>query options and key factories per feature]:::app
    wiring[App providers<br/>supply the /me query, the SignalR<br/>connection and Query cache patches]:::app
    subgraph providers[Provider contracts in packages/ui: state, actions, meta]
        session[SessionProvider<br/>Can component reads<br/>the injected permissions]:::pkg
        realtime[RealtimeProvider<br/>connection status and subscriptions]:::pkg
        payment[PaymentProvider<br/>storefront only, fake in tests]:::pkg
        errors[Error page per route<br/>later: report errors<br/>to /api/client-errors]:::pkg
    end
    ui[packages/ui<br/>DataTable, forms, layout,<br/>compound components]:::pkg
    client[packages/api-client<br/>generated types + openapi-fetch,<br/>adds X-XSRF-TOKEN from M1]:::pkg
    api[Demo.Api<br/>same-origin /api and /hubs]:::ext
    routes --> features
    features --> queries
    features --> ui
    features --> providers
    wiring -->|implements| providers
    wiring --> queries
    queries --> client
    client -->|HTTPS with session cookie| api
    wiring -->|WebSocket| api
```

## As built at M0

- Each app under [`apps/`](../../apps) has file-based TanStack Router routes (`src/routes`) and a TanStack Query client passed in through the router context.
- [`packages/ui`](../../packages/ui) has the theme tokens and its first component, a button.
- [`packages/api-client`](../../packages/api-client) has the generated types and an `openapi-fetch` client for each OpenAPI document, and CI fails if they are stale ([ADR-0010](../adr/0010-generated-api-client.md)).
- `/api/client-errors`, which [ADR-0002](../adr/0002-deployables.md) also names, isn't built: an error in the browser shows the route's error page and stays in the browser.
- Not built at M0: the feature folders, permission guards, provider contracts and app providers (from M1, with sign-in and `/me`), the CSRF header (M1) and the realtime connection.

## As built at M2 (admin and back-office shells)

- The admin app has feature folders (`src/features/sign-in`, `mfa-setup`, `tenants`) and shared pieces in `src/shared`: the session query, the `requireStaff` guard that `routes/_staff.tsx` runs in `beforeLoad`, and the step-up prompt that asks for a fresh code when a write gets 403 `auth.step_up_required`, then sends it once more.
- A signed-out visitor goes to `/sign-in?next=…` and returns there afterwards; an admin who still has to set up MFA goes to `/mfa-setup` first. When a query gets 401 later, the layout clears the session and sends the visitor to sign-in the same way.
- [`packages/ui`](../../packages/ui) now has DataTable (TanStack Table), Field, Dialog and Banner. [`packages/api-client`](../../packages/api-client) has `fieldErrors` and `isProblem` for problem details.
- [`packages/ui`](../../packages/ui) also has PermissionsProvider and `<Can>`, which know only a set of permission keys. The back office feeds them from `/api/backoffice/me`.
- The back office has `src/features/sign-in`, `mfa`, `sessions`, `settings` and `shell` (breadcrumbs, store switcher, persona banner). In `src/shared`, `requireSession` guards every signed-in route, `requirePermission(key)` guards one page, and `SessionProvider` supplies who is signed in and the store they are looking at. A guard and a refused API read throw the same error, so `RouteError` shows one 403 and one 404 page.

## As built at M3 (menus, stores and the storefront)

- The back office gained `src/features/menu` (menu, modifier groups, a store's own menu), `hours` and `taxes`. They share three pieces in `src/shared`: `StorePage` asks for a store and reads its data, `useSave` sends a form with its ETag and offers a reload after a 412, and `useChanges` holds one form dialog and says what changed.
- The storefront has `src/features/menu` (the store list and a store's menu) and `item` (an item's details with its options). It reads the storefront API without a sign-in.
- [`packages/ui`](../../packages/ui) gained `DishImage` and money formatting.

## As built at M4 (ordering and payments)

- The back office has `src/features/orders`: the live order board, all orders, one order with its discounts and refunds. Each message about the store it watches makes TanStack Query read the orders again.
- The storefront has `src/features/cart`, `checkout` and `order`. The cart stays in the browser, and the server prices it.
- Payment is a provider of the storefront itself, in `src/lib/payments`, not of `packages/ui` as drawn above. It has one form for Stripe and one for the test provider, and Stripe's script is loaded only at a checkout that needs it.
- Live changes are not a provider in `packages/ui`, as drawn above. `packages/ui/src/lib/realtime` keeps one connection open, and `src/lib/realtime` in each app says what to listen to; only these folders may import SignalR, and each app loads them after its page. The back office has one connection for the whole app, which `useLiveSession` uses to notice that the member can do something else by now. The storefront watches the store on screen, the list of stores or the order being followed, and reads it again.

## As built at M5 (reports and customers)

- The back office has `src/features/reports`: the dashboard on the home page and four reports. The store and the period are in the address, so a page can be shared and reloaded.
- `src/features/customers` has the list, a customer's page and erasing. A search is sent in the body and kept in memory, never in the address. Lists that load a page at a time share `MoreRows`.
- [`packages/ui`](../../packages/ui) gained a column chart (`src/lib/charts`), loaded only by pages that draw one. The same numbers are in a table beside it.
