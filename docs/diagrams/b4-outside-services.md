# B4 Outside services behind our interfaces

Every outside service is reached through an interface named by what it does. Vendor types never appear in the interfaces, and configuration picks the implementation for each environment.

**Decisions:** D22.2, D22.3, D19.2, D19.3, D10.5
**Key:** blue = our projects · yellow = interfaces, with the implementation per environment · grey = test suite · dashed = not built yet

```mermaid
flowchart TB
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef iface fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef later fill:#FFFFFF,stroke:#CBB333,color:#574900,stroke-dasharray:5 5
    classDef ext fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    callers[Demo.Jobs and, later,<br/>Demo.Features handlers]:::ours
    subgraph ifaces[Interfaces in Demo.Platform]
        mail[IEmailSender<br/>demo: in-app outbox<br/>local and CI: Mailpit over SMTP<br/>production: Resend]:::iface
        keys[ISigningKeyProvider<br/>configured keys: env or file]:::iface
        pay[IPaymentGateway<br/>test provider locally, in CI<br/>and in the demo; Stripe]:::iface
        blob[IBlobStore<br/>folder locally,<br/>Cloudflare R2]:::iface
        human[IHumanVerifier<br/>Turnstile]:::later
        img[IImageProcessor<br/>SkiaSharp]:::iface
        text[ITextFilter<br/>profanity library + denylist]:::iface
        domreg[IPaymentDomainRegistry<br/>Apple Pay domains]:::later
    end
    subgraph fifaces[Interfaces in Demo.Features: restaurant domain]
        tax[ITaxCalculator<br/>built-in pure functions]:::later
        reserved[IDeliveryDispatcher, ITerminalGateway<br/>names reserved]:::later
    end
    integ[Demo.Integrations<br/>implementations, one folder per vendor,<br/>registered by Demo.Api and Demo.Worker]:::ours
    contract[Shared contract test suite<br/>every fake and every real implementation]:::ext
    callers --> ifaces
    callers --> fifaces
    integ -->|implements| ifaces
    integ -->|implements, when built| fifaces
    contract -.->|checks| ifaces
```

## As built at M1

- **Email:** [`IEmailSender`](../../apps/api/src/Demo.Platform/Email/EmailMessage.cs) has two implementations in [`Demo.Integrations/Email`](../../apps/api/src/Demo.Integrations/Email): the in-app sender for demo mail, and the SMTP sender for Mailpit, wrapped so demo mail never leaves the app. The in-app sender and that guard sit beside the SMTP sender they wrap, although they call no outside service: an exception to [ADR-0017](../adr/0017-vendors-behind-capability-interfaces.md)'s rule that such implementations stay with their interface. Only the worker registers them: API endpoints queue `ops.OutgoingEmail` rows, and `EmailDeliveryJob` sends them. Resend for production arrives at M6.
- **Signing keys:** `ISigningKeyProvider` is implemented by `ConfiguredSigningKeys` in Demo.Platform itself, reading keys from configuration ([ADR-0017](../adr/0017-vendors-behind-capability-interfaces.md)). Key Vault on Azure stays a later option.
- **Menu photos (M3):** `IImageProcessor` is SkiaSharp and `IBlobStore` is a folder, both in [`Demo.Integrations/Media`](../../apps/api/src/Demo.Integrations/Media). The folder store calls no outside service, but it sits there so the Cloudflare R2 store can replace it at M6 without touching the hosts: the same exception as for email.
- **Text other visitors see (M4):** `ITextFilter` is patterns plus a local profanity library in [`Demo.Integrations/Text`](../../apps/api/src/Demo.Integrations/Text). It names the problem; the endpoint refuses the text. Nothing is sent to an outside service.
- **Payments (M4):** [`IPaymentGateway`](../../apps/api/src/Demo.Platform/Payments/IPaymentGateway.cs) has a test provider and a Stripe adapter, both in [`Demo.Integrations/Payments`](../../apps/api/src/Demo.Integrations/Payments). `Payments:Provider` picks one, and a host refuses to start with the test provider outside development, tests and demo mode. Keys are read from configuration by the names the `PaymentAccount` row holds.
- **Contract suite (M4):** [`PaymentGatewayContractTests`](../../apps/api/tests/Demo.UnitTests/Payments/PaymentGatewayContractTests.cs) runs against the test provider and against the Stripe adapter with recorded answers. A run against Stripe's own test mode waits for the test accounts.
- The dashed interfaces arrive with the milestones that need them.
