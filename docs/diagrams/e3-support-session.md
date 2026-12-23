# E3 Support session

How platform staff look at a restaurant's back office: start a session with a reason, hand over to the tenant's host, look around read-only, allow changes when needed, and end. The restaurant sees each step in its audit log and gets a notice when the session ends. Platform staff never become a tenant user; they act as "Support: &lt;name&gt; (platform staff)" with a fixed permission set ([ADR-0018](../adr/0018-support-access.md)).

**Decisions:** D1.2h, D1.2i, D1.2j, D1.2k, D1.2l, D1.2m, D8.3 (4), ADR-0018
**Key:** solid arrow = request · dashed arrow = response

```mermaid
sequenceDiagram
    actor S as Platform admin (platform staff)
    participant AD as Admin app (admin host)
    participant P as API platform routes
    participant BO as Back office (tenant host)
    participant T as API back-office routes
    participant DB as Support sessions, audit chain, notices
    actor O as Restaurant Owner

    S->>AD: Start support session: tenant and reason
    AD->>P: POST /api/platform/support-sessions
    P-->>AD: 403 step-up needed (unless MFA in the last 5 minutes, or the demo admin)
    S->>AD: Confirm it's you (authenticator code)
    AD->>P: POST /api/platform/support-sessions (again)
    P->>DB: Session row (60-minute limit, 15 minutes idle), support.session_started on the tenant's chain
    P-->>AD: 201 session

    S->>AD: Open back office
    AD->>P: POST .../{id}/handoff
    P-->>AD: Back-office link with a one-time code, valid 60 seconds
    AD->>BO: Opens /manage/support with the code in the URL fragment (kept out of logs)
    BO->>T: POST /api/auth/support with the code
    T->>DB: Code used once, session open and for this tenant
    T-->>BO: __Host-support cookie for this host

    loop Each request
        BO->>T: Request with the support cookie
        T->>DB: Session still open and within its limits, idle limit moved on (at most once a minute)
    end
    BO->>T: GET /api/backoffice/me
    T-->>BO: Support identity, read-only, ends at, admin link
    Note over BO: Amber banner: can look but not change anything

    BO->>T: A write (e.g. rename a device)
    T->>DB: support.write_refused
    T-->>BO: 403 support.read_only

    S->>BO: Allow changes (banner link)
    BO->>AD: Opens the admin app: /support?session=...&ask=allow
    S->>AD: Reason, then Confirm it's you
    AD->>P: POST .../{id}/allow-changes
    P->>DB: Changes allowed for the rest of the session, support.changes_allowed
    BO->>T: GET /api/backoffice/me (on focus or navigation)
    Note over BO: Red banner: can make changes
    BO->>T: The write again
    T->>DB: The change, audited with the admin and the session
    T-->>BO: 200

    S->>BO: End session (banner)
    BO->>T: POST /api/auth/sign-out (removes the support cookie)
    BO->>AD: Opens the admin app: /support?session=...&ask=end
    S->>AD: End session
    AD->>P: POST .../{id}/end
    P->>DB: Ended, support.session_ended, notice for the restaurant
    Note over DB: The worker ends sessions at their 60-minute or idle limit the same way. Another admin, a staff suspension or the tenant's suspension ends them as revoked

    O->>T: GET /api/backoffice/notices (audit.read)
    T-->>O: Who, why, when, how it ended, whether changes were allowed, what it did
    O->>T: POST /api/backoffice/notices/{id}/read (dismiss)
```

## As built at M2

All of the above. The demo admin may start sessions only in the shared demo restaurants, and there a session with changes allowed may change devices and menu prices, but not the text of a menu (the public tour corrects a price); a change stays until the planned nightly reset job restores them ([ADR-0020](../adr/0020-jobs-in-a-worker.md)). Off-limits to support even with changes allowed: refunds, payment settings, performance runs, POS-only permissions, roles and staff changes, the audit log and the staff's own account pages ([ADR-0018](../adr/0018-support-access.md)).
