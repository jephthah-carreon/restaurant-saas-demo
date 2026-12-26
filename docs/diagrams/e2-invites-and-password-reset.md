# E2 Invites and password reset

How staff are invited and how a forgotten password is reset. Emails are written in the same transaction as the change and sent by the worker. Demo restaurants can't invite and demo personas can't be reset, so no visitor makes one. An invite never sets the password of an existing account.

**Decisions:** D7.1, D7.4, D19.2, D11.1
**Key:** solid arrow = request · dashed arrow = response

```mermaid
sequenceDiagram
    actor O as Owner
    participant A as API
    participant D as SQL Server
    participant W as Worker
    participant M as Mailpit or Resend
    actor N as Invited person
    O->>A: POST /api/backoffice/staff/invites: email, role and stores
    A->>D: Membership without an account, invite with hashed token, 7 days, plus an email row
    W->>D: Read the queued email
    W->>M: Send the invite email
    N->>A: Open the link, /manage/accept-invite: POST /api/auth/invites/lookup
    A->>D: Check hash, unused, not revoked, not expired
    alt No account for the invited email
        N->>A: Accept with a new password
        A->>D: Create the account, link the membership, mark the invite accepted
    else Account already exists
        N->>A: Accept with that account's password
        A->>D: Link the membership, mark the invite accepted
    end
    Note over N,A: Then sign in as usual, with MFA when the account or restaurant needs it
    Note over N,A: Password reset
    N->>A: From /manage/forgot-password: POST /api/auth/password-reset on the current host
    A-->>N: 202 whether or not the account exists
    A->>D: If it exists here, token valid 30 min, plus an email row
    W->>M: Send the reset email, link back to the same host
    N->>A: From /manage/reset-password: POST /api/auth/password-reset/confirm with the token and a new password
    A->>D: Save, end the account's sessions here (others end within 5 minutes)
    Note over N,A: MFA is still required at the next sign-in
```

## As built at M1

- The routes are in [`InviteEndpoints.cs`](../../apps/api/src/Demo.Api/Auth/InviteEndpoints.cs) and [`PasswordResetEndpoints.cs`](../../apps/api/src/Demo.Api/Auth/PasswordResetEndpoints.cs). An inviter can only grant a role and stores within their own. Accepting is refused while the browser is signed in as another account. A reset link is emailed at most once in 5 minutes, and demo personas can't be reset.
- Emails are `ops.OutgoingEmail` rows, sent by [`EmailDeliveryJob`](../../apps/api/src/Demo.Jobs/EmailDeliveryJob.cs) through `IEmailSender` ([B4](b4-outside-services.md)). Resend replaces Mailpit in production from M6.
- The pages are in the back office: [`accept-invite.tsx`](../../apps/backoffice/src/routes/accept-invite.tsx), [`forgot-password.tsx`](../../apps/backoffice/src/routes/forgot-password.tsx) and [`reset-password.tsx`](../../apps/backoffice/src/routes/reset-password.tsx). A link's token is in its fragment, so it reaches no server log.
- A reset leaves the lockout of an account with MFA as it is, since the lockout also limits guesses at the second step.
