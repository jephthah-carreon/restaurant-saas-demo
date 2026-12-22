# ADR-0017: Outside vendors behind capability interfaces

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D19.2, D22.2, D22.3, R13

## Context

The product talks to outside services: email now, then payments, image processing, human verification and blob storage. Tests and the public demo must run without real vendors, since a demo visitor must never trigger a real email or payment. Vendors change their APIs, prices and free tiers. Two later demos will reuse the platform code, so the interfaces can't be restaurant-specific.

## Decision

**Each outside dependency sits behind an interface named for what it does, not who provides it.**

- **Rules:**
  - Vendor types never appear in an interface's methods.
  - Every method takes a `CancellationToken`. Callers pass the request's token, except for work that must finish once it starts, such as payment captures and outbox delivery, which gets the host's stopping token instead.
  - Inputs and outputs are `sealed record`s.
  - HTTP calls without a vendor SDK are typed clients registered with `AddHttpClient<T>()`.
- **Where things live:**
  - Platform interfaces (`IEmailSender`, `ISigningKeyProvider`, `IBlobStore`, `IImageProcessor`, and later `IPaymentGateway`, `IHumanVerifier`, `ITextFilter`) live in `Demo.Platform`.
  - Restaurant-specific ones will live in `Demo.Features`, starting with `ITaxCalculator` in M3.
  - Vendor implementations live in `Demo.Integrations`, one folder per vendor. Implementations that call no outside service stay with their interface, such as `ConfiguredSigningKeys` reading keys from configuration; the in-app email sender and the local-folder blob store are exceptions, beside the vendor ones they stand in for. `Demo.Integrations` is the only project that references vendor SDKs, and only the API and worker hosts reference it. Architecture tests enforce both rules.
  - The host picks the implementation from configuration (`Email:Provider`, and later `Payments:Provider` and `HumanCheck:Provider`).
- **As built in M1, email:**
  - Features queue mail in an outbox.
  - A worker job delivers it with retries through `IEmailSender`.
  - The in-app sender keeps demo and local mail inside the app, and the SMTP sender delivers to Mailpit locally and in CI.
  - Mail for a demo persona never leaves the app.
- **Decided for go-live (M6):**
  - **Resend** (free tier: 3,000 a month, 100 a day) is the production email sender, behind a small own `HttpClient` wrapper because its .NET package is pre-1.0.
  - **Amazon SES** is the fallback: about $0.10 per 1,000 emails, but it needs an AWS account and a sandbox review. Switching means writing one new sender class.

## Options considered

- **Capability interfaces with implementations in one integrations project (chosen).** Fakes for tests and the demo come free, and a vendor change stays in one folder.
- **Calling vendor SDKs directly from features.** Less code at first, but every test needs the vendor or a mock of its SDK, and vendor types spread through the code.
- **An interface for every service, including our own** (as some .NET guidance suggests, for mocking). That adds layers without adding value here. Our own handlers are concrete and tested against the database ([ADR-0003](0003-concrete-handlers.md), [ADR-0011](0011-test-stack.md)).

## Trade-offs

- Each interface hides vendor features that don't fit the capability. When one is needed, the interface grows on purpose.
- Fakes can drift from real behaviour. A shared contract test suite will run against each fake and, nightly, against each real implementation in its test mode, starting with payments.

## Consequences

- Payments (M4), images (M3) and human verification (M4) follow the same pattern.
- Revisit an interface when a second vendor for the same capability doesn't fit it.
