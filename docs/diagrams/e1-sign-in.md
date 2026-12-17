# E1 Sign-in: real path and demo handoff

How a person signs in to a restaurant's host: with a password and an optional second step, with a passkey, or as a demo persona handed over from the landing site. Cookies are host-only, so each tenant host has its own session. MFA is optional per person unless the restaurant requires it.

**Decisions:** D7.1, D7.2, D7.3, D7.5, D1.2d
**Key:** solid arrow = request · dashed arrow = response

```mermaid
sequenceDiagram
    actor V as Browser
    participant L as Landing app
    participant T as Tenant host app
    participant A as API auth routes
    participant I as Identity tables
    alt Real sign-in with a password
        V->>T: Open the sign-in page on the tenant host
        V->>T: Email and password
        T->>A: POST /api/auth/sign-in with X-XSRF-TOKEN
        A->>I: Check password, lockout and a membership in this tenant
        alt Wrong password or no membership
            A-->>T: Generic no-access error
        else 5 failed attempts
            A-->>T: Locked for 15 min, same generic error
        else MFA off, tenant does not require it
            A->>I: Create a session row
            A-->>T: Host-only session cookie
        else MFA on
            A-->>T: 202, second step needed, 5-minute second-step cookie
            V->>T: Authenticator code or recovery code
            T->>A: POST /api/auth/sign-in/second-factor
            alt Wrong code, 5 failures in all
                A-->>T: Locked for 15 min, same generic error
            else Right code
                A->>I: Create a session row
                A-->>T: Host-only session cookie
            end
        else Tenant requires MFA, user has none
            A->>I: Create a session row, limited to setting up MFA
            A-->>T: Host-only session cookie, set up MFA now
            V->>T: Register a passkey or an authenticator app
            T->>A: POST under /api/auth/mfa
            A-->>T: Same session, cookie reissued in full
        end
    else Passkey sign-in, no password
        V->>T: Choose sign in with a passkey
        T->>A: POST /api/auth/passkey/options, then /api/auth/passkey/sign-in
        A->>I: Check the passkey and a membership in this tenant
        A->>I: Create a session row
        A-->>T: Host-only session cookie
    else Demo persona
        V->>L: Sign in as Manager
        L->>T: Redirect to /demo/start with persona and next page
        T->>A: Auto-POST /api/auth/demo/{persona}
        alt Demo:Enabled off, or no member with that persona key here
            A-->>T: 404
        else Demo on
            A->>I: Session row for the persona's membership, 2 hours
            A-->>T: Host-only session cookie
            T-->>V: Redirect to next, relative paths only
        end
    end
```

## As built at M1

- The routes are in [`AuthEndpoints.cs`](../../apps/api/src/Demo.Api/Auth/AuthEndpoints.cs), [`MfaEndpoints.cs`](../../apps/api/src/Demo.Api/Auth/MfaEndpoints.cs) and [`DemoSignInEndpoints.cs`](../../apps/api/src/Demo.Api/DemoSignIn/DemoSignInEndpoints.cs). Until MFA is set up, every other endpoint answers 403 `auth.mfa_setup_required`.
- A demo persona is found by the `DemoPersonaKey` on a membership in the host's restaurant; its session lasts 2 hours and skips the password and MFA. Each demo sign-in gets its own session ID, recorded with the actor on the audit entries written during that visitor's requests. The admin host has its own demo sign-in for the platform demo admin.
- Sign-in, the second step, passkey sign-in and demo sign-in have their own per-IP rate limits ([`deploy/README.md`](../../deploy/README.md) lists them).
