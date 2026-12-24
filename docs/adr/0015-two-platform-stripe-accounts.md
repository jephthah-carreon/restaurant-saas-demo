# ADR-0015: Payments through two platform Stripe accounts

- **Status:** Accepted
- **Date:** 2026-12-25
- **References:** D10.1, D10.2, D10.3, D5.6, D22.2, R6

## Context

The demo has restaurants in the US and in Australia. A Stripe account belongs to a country: PayTo, BECS debit and Australian card readers need an Australian account, and Cash App Pay needs a US one. In a real product each restaurant would connect its own account through Stripe Connect. The demo takes test payments only, and visitors must be able to open a restaurant in a minute. The order code also has to run in tests and on a laptop that has no Stripe keys.

## Decision

**The platform has two Stripe accounts in test mode, one for each market, and every restaurant takes payments through the account of its market. The code asks an interface of our own for payments, and Stripe is one implementation of it.**

- **Accounts are rows.** `platform.PaymentAccount` has one row for each market, with the provider, the account's id, test or live mode, its currency and the pinned API version. It holds the names of the configuration keys for the secrets, never the secrets. A restaurant's market leads to its account.
- **[`IPaymentGateway`](../../apps/api/src/Demo.Platform/Payments/IPaymentGateway.cs)** starts, finds, cancels and refunds a payment. Every call names the account. `Payments:Provider` chooses Stripe or the test provider, which calls nobody and takes no money. Outside development, tests and demo mode a host refuses to start with the test provider.
- **Our rows come first.** At checkout, an order and its payment row are saved before the provider is asked. A staff discount on an unpaid order starts the new payment first and saves it after, when nobody could have paid it yet. Either way the row's id is the idempotency key, so asking twice does the work once. Refunds work the same way ([E6](../diagrams/e6-refunds.md)).
- **Only the provider says that an order is paid.** It calls one webhook address for each market, `/api/webhooks/stripe/us` and `/au`, each with its own signing secret. The restaurant is found through our own payment row. The ids Stripe sends back have to agree with it, and nothing is trusted from them alone ([E4](../diagrams/e4-checkout-and-payment.md)).
- **Card details never reach the API.** The browser sends them to Stripe through its Payment Element. We keep the method, the brand and the last four digits.

**As of M4:** everything above is built. The local stack, CI and the demo use the test provider, and the Stripe adapter is tested with recorded answers and signed sample events. Not built yet: a run against real test accounts, a payment method configuration for each market, and the Apple Pay domains of the restaurants.

## Options considered

- **Two platform accounts (chosen).** Each market has its own currency, payment methods and card readers, with nothing to set up for a new restaurant.
- **One US account.** Cards work in Australian dollars, but Australian methods and readers don't, so half of the demo would show something untrue.
- **Stripe Connect.** What a real product needs: each restaurant is the merchant and gets its own payouts. It adds onboarding, webhooks and domains for each connected account, about 3 to 5 days of work, and a visitor's own restaurant would have to go through it too.
- **Calling Stripe from the handlers.** Less code at first. Tests, CI and local work would all need keys and a network, and a second provider would touch every handler.

## Trade-offs

- All restaurants of a market share one account, so its rate limits and its dashboard are shared, and money couldn't be paid out to each restaurant. With test payments that costs nothing.
- The test provider can drift from Stripe. One set of contract tests runs against both, but the Stripe side answers from recordings until the accounts exist.
- An order can exist whose payment never started. It is cancelled at once, or expires after 30 minutes.

## Consequences

- A new market needs its value in the code, a row, three keys (secret, public and webhook signing) and a webhook, and no change to checkout.
- Moving to Connect adds the connected account to the restaurant and to each call, and its webhooks map that account to the restaurant.
- Changing the API version means a new webhook on Stripe's side, a migration for the row and a matching version of the client. A test fails when the client and the rows differ.
- Revisit before any real payment is taken: that needs Connect, or an account for each restaurant.
