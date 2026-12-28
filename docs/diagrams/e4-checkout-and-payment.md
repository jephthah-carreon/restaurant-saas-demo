# E4 Checkout, payment and webhook

From the cart to an order in the kitchen. The browser never decides a price, and never says that an order is paid.

**Decisions:** D10.3, D5.6, D10.1, D9.4, D5.2, [ADR-0015](../adr/0015-two-platform-stripe-accounts.md), [ADR-0007](../adr/0007-signalr-and-a-transactional-outbox.md)
**Key:** solid arrow = request · dashed arrow = response · Provider = Stripe, or the test provider locally, in CI and in the demo

```mermaid
sequenceDiagram
    actor C as Customer
    participant S as Storefront SPA
    participant A as API
    participant D as SQL Server
    participant P as Payment provider
    C->>S: Change the cart
    S->>A: POST quote with the cart
    A-->>S: 200, every line, discount, tax and the total. Nothing is saved
    C->>S: Fill in the details and the card, tap Pay
    S->>A: POST orders: cart, details, the total they saw, Idempotency-Key
    A->>D: Price the cart again, look for room at the pickup time
    alt Something can't be ordered, or the total is another one now
        A-->>S: 409 checkout.not_orderable or checkout.total_changed + the new quote
        S-->>C: What changed, nothing was charged
    else The pickup time is full
        A-->>S: 409 checkout.pickup_time_gone
    else The order this one replaces is already paid
        A-->>S: 409 checkout.already_paid
    else It can be ordered
        opt It replaces an order that wasn't paid
            A->>P: Cancel that order's payment
        end
        A->>D: One transaction, one store at a time: next number, room checked again, order awaiting payment, payment row
        A->>P: Start the payment, idempotency key = our payment row
        alt The provider refuses or doesn't answer
            A->>D: Cancel the order
            A-->>S: 409 checkout.total_too_small or 503 checkout.payment_unavailable
        else It is started
            A->>D: Keep the provider's id
            A-->>S: 201, order number, private token, client secret
            S->>P: Pay with the card, straight from the browser
            alt Declined
                P-->>S: Declined
                S-->>C: Try again, the same order and payment
            else Paid
                P-->>S: Paid, or still processing
                S-->>C: Order number and a link to follow it
            end
        end
    end
    P->>A: POST /api/webhooks/{provider}/{market}, signed
    alt Signature wrong or older than 5 minutes
        A-->>P: 400
    else Seen before, or not a payment of ours
        A-->>P: 200, nothing is done
    else The ids sent with it don't match our payment row
        A-->>P: 400, and an error in the log
    else Payment succeeded
        A->>D: Find the restaurant by our payment row, then work as that restaurant
        alt Another amount or currency than asked
            A->>D: Payment mismatched, the order waits for staff
        else The order ended, or a discount replaced this payment
            A->>D: Payment unused, all of it goes back (E6)
        else
            A->>D: One transaction: order paid, history, confirmation email, event id, outbox message
        end
        A-->>P: 200
        Note over A,D: The outbox tells the kitchen's board and the customer's page (D3)
    end
```

## Rules it follows

- **The total has to be the one the customer saw.** Any difference is a refusal with the new price, never a charge.
- **A combo is one line of the cart** with a choice for each part. The quote and the order share its price over its parts and tax each part as what it is ([ADR-0021](../adr/0021-combos.md)); the order keeps a line for the combo and one for each part.
- **One request makes one order.** The idempotency key gives a repeated request its first successful answer again, and the order keeps the key as a second guard.
- **An order whose answer was lost** is replaced by the customer's next one, which names it by its idempotency key.
- **The provider is asked after the order is saved,** outside the transaction, so a slow answer doesn't hold up the other orders of the store.
- **Nobody pays within 30 minutes:** a job stops the payment at the provider and then expires the order. If the payment went through, it wins: the job marks the order paid itself, since the provider's message may never come. The board says when an order was paid late, so staff can check that it is still wanted. An order for a later pickup time expires at that time when it comes first, but never within 5 minutes of placing it.
- **Any answer but 200 makes the provider send the event again,** for days. Two events at the same moment are done one after the other.
- **The private token opens the order** for whoever holds it. Only its hash is stored. The link in the confirmation email has a token of its own.

## As built at M4

- [`Checkout`](../../apps/api/src/Demo.Features/Ordering/Checkout.cs), [`CheckoutEndpoints`](../../apps/api/src/Demo.Api/Storefront/CheckoutEndpoints.cs), [`PaymentWebhookEndpoints`](../../apps/api/src/Demo.Api/Webhooks/PaymentWebhookEndpoints.cs), [`PaymentEvents`](../../apps/api/src/Demo.Features/Payments/PaymentEvents.cs) and [`UnpaidOrdersJob`](../../apps/api/src/Demo.Jobs/UnpaidOrdersJob.cs).
- **With the test provider** there is no webhook: the page sends the payment to `/test-payments`, which hands the same event to the same code. That address answers 404 where another provider takes the payments.
- **With Stripe** the flow is tested with recorded answers and signed sample events. The run against real test accounts is still to come, with the payment method configuration for each market and the Apple Pay domains.
- **Demo restaurants,** shared or a visitor's own, take only made-up customers, addresses and notes.
