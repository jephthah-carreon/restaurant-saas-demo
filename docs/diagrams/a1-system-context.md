# A1 System context

Who uses the system and which outside services it depends on (C4 level 1).

**Decisions:** D1.1, D3.1, D19.2, D20.1, D22.2
**Key:** green = people · blue = our system · grey = outside services

```mermaid
flowchart LR
    classDef person fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef ext fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    visitor([Portfolio visitor<br/>tries personas and tours]):::person
    customer([Customer<br/>orders and pays as a guest]):::person
    staff([Restaurant staff<br/>Owner, Manager, Reports, Auditor]):::person
    platform([Platform staff<br/>admin app and support sessions]):::person
    sys[Restaurant ordering and back-office SaaS<br/>multi-tenant, US and AU markets]:::ours
    stripe[Stripe test mode<br/>US and AU platform accounts]:::ext
    resend[Resend<br/>real-path email only]:::ext
    cf[Cloudflare<br/>DNS, proxy, R2 storage, Turnstile]:::ext
    grafana[Grafana Cloud<br/>logs, traces, alerts]:::ext
    uptime[UptimeRobot or Better Stack<br/>uptime checks, status page]:::ext
    visitor -->|one-click demo sign-in| sys
    customer -->|browse, order, pay, track| sys
    staff -->|run the restaurant| sys
    platform -->|manage tenants, support| sys
    sys -->|payments and refunds| stripe
    stripe -->|signed webhooks| sys
    sys -->|invites, resets, receipts| resend
    resend -->|signed delivery and bounce webhooks| sys
    sys -->|images, backups, bot checks| cf
    sys -->|telemetry| grafana
    uptime -->|checks health every 5 min| sys
```

## As built at M0

The system ran locally only, with four hello-page apps and an API that had no features.

## As built at M8

Everyone in the picture can use the system, still only locally: customers order and pay, restaurant and platform staff sign in, and visitors sign in as a persona with one click. Payments can use Stripe's test mode; without Stripe keys a built-in test provider takes its place. Emails go to a local mailbox, and photos stay on the machine. Production, with Cloudflare, Resend, Grafana Cloud and the uptime monitor, starts at M6, which isn't built yet.
