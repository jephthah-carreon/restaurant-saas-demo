# ADR-0005: ASP.NET Core Identity with a cookie per tenant host

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D1.2c, D1.2d, D1.2m, D5.7, D7.1, D7.2, D7.3, D7.4, D7.5, D22.2

## Context

Restaurant staff sign in to a back office. One person may work for several restaurants. Platform staff run the whole system from an admin app, and their accounts must never be confused with a tenant's. The storefront and back office are served from the tenant's own host, `{tenant}.<domain>`, the admin app from `admin.<domain>`, and the API sits under `/api` on each, so there is no CORS. Every tenant subdomain is the same _site_, though, so `SameSite=Lax` alone doesn't stop a sibling subdomain from posting forms. A visitor to the public demo also needs a one-click way in.

## Decision

**ASP.NET Core Identity (.NET 10), with an HTTP-only cookie that belongs to one host.** No tokens are kept in JavaScript, and there is no bearer fallback.

- **Accounts:** one account per person with memberships in many tenants. Signing in on a tenant host checks both the password and a membership in that tenant. Every failure gets the same answer, and 5 failures lock the account for 15 minutes.
- **Cookies:** `__Host-session` on each tenant host, valid for 12 hours of idleness and 7 days at most. Each session has a row in `ops.UserSession` (under row-level security), checked on every request, so revoking it is instant. The security stamp is rechecked every 5 minutes. "Your sessions" lists and ends the sessions in this tenant. Permissions are loaded on each request, not stored in the cookie.
- **CSRF:** a write must carry `Sec-Fetch-Site: same-origin` (or else the host's own `Origin`) and an antiforgery token in `X-XSRF-TOKEN`. The token comes from the readable `__Host-XSRF-TOKEN` cookie, which the generated API client sends. Webhooks opt out.
- **MFA:** passkeys (also usable alone, without a password), an authenticator app, and 10 recovery codes. There is no SMS or email code. MFA is optional for each member, and a tenant can require it for all staff. Tenant passkeys use the bare domain, so one passkey works on every tenant host.
- **Platform staff** are a separate kind of user, with their own `PlatformUser` table, cookie (`__Host-platform-session`, 30 minutes idle, 8 hours at most), and an authenticator app as their mandatory MFA, set up at first sign-in. Their passkeys will use `admin.<domain>` (the table is ready; sign-in with them isn't built yet). Step-up (MFA within the last 5 minutes) is built and waits for the first risky admin actions in M2. On the admin host the API connects as the platform database login.
- **Invites and password reset** send one-time tokens, stored hashed, through the email outbox ([ADR-0017](0017-vendors-behind-capability-interfaces.md)).
- **Demo sign-in**, behind `Demo:Enabled`:
  - Fixed persona keys sign a visitor in as a shared demo account for 2 hours, without a password or MFA. That visitor only sees their own session.
  - On the admin host, each visitor gets a temporary "Demo admin". Ones older than 24 hours are deleted at the next demo admin sign-in.
  - Sign-in and demo sign-in are rate-limited for each client address.
- **The identity seam:** feature code reads who is acting through `ICurrentActor` and `IAuditContext`, never `HttpContext.User` or `UserManager`. An outside sign-in provider later would change only the sign-in module.

## Options considered

- **Identity with host-only cookies (chosen).** Built in, maintained by Microsoft, and it includes passkeys from .NET 10. Host-only cookies make it impossible for a session to cross tenants.
- **An outside identity provider** (Entra ID, Auth0, Clerk). Hosted MFA and federation, but a per-user cost, a redirect flow on every tenant host, and less to show in a portfolio. The `ICurrentActor` seam keeps this open for platform SSO.
- **JWT bearer tokens in the browser.** Tokens readable by JavaScript, refresh flows, and no instant revocation. Same-origin hosting makes cookies the simpler and safer choice.
- **One cookie shared across subdomains.** Fewer sign-ins for people in several tenants, but one stolen cookie would reach every tenant.

## Trade-offs

- A person in several restaurants signs in once on each host. Their passkey works everywhere, which softens this.
- Checking a session row on every request costs one key seek, accepted in exchange for instant revocation on every node.

## Consequences

- Native apps and POS devices (later scope) will need OIDC and device pairing tokens instead of cookies.
- Support sessions (M2) build on platform identity and are recorded in their own ADR.
- Revisit if platform staff need single sign-on, or tenants ask for sign-in through their own identity provider.
