# ADR-0014: Money in integer minor units, largest-remainder rounding

- **Status:** Accepted
- **Date:** 2026-12-23
- **References:** D9.2, D10.5, R3

## Context

Prices, taxes, discounts, tips and refunds all have to add up to the cent, on screen, in the database and at the payment provider. Floating-point amounts drift, and rounding each line on its own can leave a total that differs from its parts. The demo has US restaurants, whose prices exclude tax, and Australian ones, whose prices include it. A refund of one line must return exactly the tax that line paid.

## Decision

**One `Money` type holds every amount as a whole number of cents with its currency, and it is the only place that rounds.**

- **In C#:** [`Money`](../../apps/api/src/Demo.Platform/Monetary/Money.cs) refuses a fraction of a cent, and refuses to add two currencies. A calculated amount goes through `Money.Round`, which rounds halves away from zero. An architecture test fails the build on any other `Math.Round`.
- **In the API:** an amount is `{ "amount": 1250, "currency": "USD" }`, in minor units, the form Stripe uses. The apps add integers and format them with `Intl.NumberFormat`.
- **In the database:** amounts are `decimal(12,2)` and tax rates are fractions in `decimal(7,6)`. The currency is stored once per row that holds money; menu prices use the restaurant's currency.
- **Sharing an amount:** `Money.Allocate` shares it in proportion to weights. It rounds every share down, then gives the cents left over to the largest remainders, so the shares always add up to the amount.
- **Tax:** each component (state, county, city and so on) is calculated on the whole order, rounded once, then shared back to the lines the same way. For prices that include tax, the tax is taken out of the price instead of added.

**As of M3:** menus, store prices and the tax calculator use it. Orders, discounts, tips and refunds follow in M4.

## Options considered

- **Integer minor units with a `Money` type (chosen).** Exact in JSON and JavaScript, and the same form the payment provider takes.
- **Decimal strings in the API.** Exact too, but every screen would need a decimal library, and every payment call a conversion.
- **Plain `decimal` in C#.** Exact enough, but nothing stops a stray rounding or a sum of two currencies.
- **Rounding tax per line.** Makes refunds simple, and the order's tax can then differ from rate times subtotal by a cent or two.

## Trade-offs

- Only currencies with two decimals work: USD, AUD and NZD. A currency such as JPY needs the type to know its number of decimals.
- The database keeps decimals while the API sends integers, so amounts convert at the edge. Reports in SQL stay readable in return.

## Consequences

- Line taxes always add up to the order's tax, so a line refund can return its exact share.
- Property tests check that shares add up for any amount and weights.
- Revisit when a restaurant needs a currency without two decimals.
