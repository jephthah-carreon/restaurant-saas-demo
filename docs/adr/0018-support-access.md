# ADR-0018: Support access through visible, audited sessions

- **Status:** Accepted
- **Date:** 2026-12-22
- **References:** D1.2h, D1.2i, D1.2j, D1.2k, D1.2l, D1.2m, D8.3 (4)

## Context

Platform staff sometimes need to see a restaurant's back office to answer a question or fix a setting. Restaurants trust the platform with their money and their staff, and the audit log exists so an Owner can see who changed what. Support access has to fit that: staff should get in quickly, but every visit must be visible to the restaurant, limited in time, and unable to touch what only the Owner should control.

## Decision

**Platform staff reach a tenant's data only through a support session: started with a reason, read-only by default, shown to the restaurant as it happens and afterwards.**

- **Starting:** an admin starts a session in the admin app with a typed reason (up to 500 characters) and a fresh MFA check (skipped for the demo admin persona). Each admin has one open session at a time. A session lasts at most 60 minutes and ends after 15 minutes without use (an order board that refreshes itself isn't use); a new session needs a new reason.
- **Entering the back office:** the admin app asks for a one-time code for its own open session. The code is valid for 60 seconds, travels in the URL fragment so it stays out of server logs, and is exchanged on the tenant's host for a support cookie of its own (`__Host-support`). Every request checks the session row on the server (open, within its limits, this tenant), so ending or revoking it takes effect at once.
- **Who the restaurant sees:** "Support: &lt;name&gt; (platform staff)" with the fixed **Platform Support** permission set defined in code. It is never in the tenant's staff list, and no tenant user is impersonated. It holds every back-office and shared permission except POS-only ones, the sensitive permissions (refunds, payment settings, the audit log, performance runs) and the permissions that change who holds which role (`roles.write`, `staff.write`), and the staff's own account pages stay closed to it.
- **Read-only until allowed:** every write is refused with `403 support.read_only` and recorded as `support.write_refused` on the tenant's audit chain. "Allow changes" is an admin-host action with a fresh MFA check (skipped for the demo admin persona) and a typed reason. It is one-way for the rest of the session and recorded once as `support.changes_allowed`. Writes the set covers then go through as the admin, each audit entry naming the admin and the session; the rest stay refused and recorded.
- **Visible while it lasts:** a banner sits on every back-office page: amber while read-only, red once changes are allowed, with the time left, "Allow changes" and "End session". Allow changes opens the admin app for the MFA check and the reason. End session signs out of the tenant host first, so the support cookie goes, then the admin confirms the end in the admin app.
- **Visible afterwards:** however a session ends (by the admin or by signing out, at its time limit, when idle, or revoked: by another admin, a staff suspension, or the tenant's suspension or deletion), its end is audited as `support.session_ended` and the restaurant gets a notice: who, why, when, how it ended, whether changes were allowed, and what the session did, read from the audit log. The Owner, and anyone with `audit.read`, reads and dismisses notices in the back office.
- **No prior consent:** a restaurant doesn't approve a session in advance; it sees every session instead.
- **Shared demo restaurants:** the demo admin may only enter the seeded tenants, which a planned nightly reset job will restore ([ADR-0020](0020-jobs-in-a-worker.md)); until it ships, a change there stays. There a session with changes allowed may change devices, the change the public tour demonstrates; the restaurant's own staff and read-only sessions can't.

## Options considered

- **Visible, audited sessions with no prior consent (chosen).** Support starts quickly, and the restaurant still sees everything: the audit log, the notice and the banner.
- **Impersonating a tenant user.** The simplest way to see what the user sees, but the audit trail would say the user did what support did, which defeats the point of an audit log that shows who really made a change.
- **Tenant-granted access windows** (like Salesforce's login access or Microsoft's Customer Lockbox): the Owner grants a time window before support can enter. Stronger consent, but every support request waits on the Owner. **Documented as the later option:** a setting per tenant to require a grant, checked when a session starts.

## Trade-offs

- Without prior consent, a restaurant learns about a session while or after it happens, not before. The limits (60 minutes, read-only by default, the off-limits list) and the notice make up for that.
- "Allow changes" happens on the admin host because the tenant host has no platform sign-in to step up with. The banner's buttons therefore open the admin app, one more step for the admin.
- The banner counts down in the browser and doesn't poll, since polling would keep the idle timer alive. It turns red when the back office next reads the session.

## Consequences

- New back-office features need no support-specific code: the Platform Support set and the read-only rule apply to every endpoint that declares a permission (D8.3), and the permission matrix test covers support sessions.
- A new non-sensitive back-office permission joins the Platform Support set automatically, because the set is derived from the catalogue; a sensitive one stays out unless it is added on purpose.
- Tenant-granted windows can be added at session start without changing the rest.
- Revisit if restaurants ask to approve sessions in advance, or support needs a write the set doesn't cover.
