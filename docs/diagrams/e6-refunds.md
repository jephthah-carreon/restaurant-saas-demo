# E6 Refunds

How money goes back for a paid order: all of it, some of the lines, or an amount, with the tip apart. [E5](e5-order-lifecycle.md) has what a refund does to the order's states.

**Decisions:** D10.4, D9.4, D5.2, D5.7, D10.5, [ADR-0014](../adr/0014-money-in-minor-units.md), [ADR-0015](../adr/0015-two-platform-stripe-accounts.md)
**Key:** solid arrow = request · dashed arrow = response

```mermaid
sequenceDiagram
    actor M as Manager
    participant B as Back-office SPA
    participant A as API
    participant D as SQL Server
    participant P as Payment provider
    participant W as Worker
    M->>B: Choose what to give back and why
    B->>A: POST refunds/preview, If-Match
    A-->>B: 200, what goes back for each line, with its tax
    M->>B: Give it back
    B->>A: POST refunds, If-Match, Idempotency-Key
    alt The order changed since it was read
        A-->>B: 412, read it again
    else More than is left
        A-->>B: 400 with field errors
    else Nothing to give back, or too late to cancel
        A-->>B: 409 order.not_refundable or order.step_refused
    else
        A->>D: One transaction: refund pending with its lines and taxes, amount held on the order, order cancelled when asked, audit entry
        A->>D: Note that it is being sent
        A->>P: Refund, idempotency key = our refund row
        alt Done
            P-->>A: Succeeded
            A->>D: Refund succeeded, payment status, credit receipt by email
        else Refused
            P-->>A: Refused
            A->>D: Refund failed, its amount is let go
        else Slow method
            P-->>A: Pending
            A->>D: Keep the provider's id, the amount stays held
        else No answer
            Note over A,D: It stays pending and its amount stays held
        end
        A-->>B: 200, the order with its refunds + ETag
    end
    opt No answer, or money that paid for nothing
        loop Every minute, for up to 23 hours after it was first sent
            W->>D: Refunds the provider hasn't confirmed
            W->>P: Does the payment have this refund already?
            W->>P: If not: the same refund, the same key
            W->>D: Record the answer
        end
    end
    opt The provider settles it later
        P->>A: Webhook: refund succeeded or failed
        A->>D: The same step as above, once
    end
```

## Rules it follows

- **The amount is held first.** Two refunds at the same moment can't use the same money, because the second one no longer has the version it read.
- **Everything adds up.** A refund is a share of what earlier ones left, so after the last one each line, discount and tax has given back exactly what was paid.
- **No answer is not a no.** Only a refusal lets the amount go. The same refund sent again does its work once, for as long as the provider remembers it (24 hours). After 23 hours it isn't sent again; the worker only keeps asking whether the provider has it, and its job fails so someone looks.
- **A refund that went through can still fail,** days later. Then its amount can be given back again. The board and the order list say so until a later refund takes its place. A payment that paid for nothing keeps its mark, since it is given back at the provider.
- **The order keeps its status,** unless a full refund cancels it, which only works before anyone starts preparing it.
- **It counts on the day it was given,** not on the day of the order.
- **Money nobody asked for** (E4) gets a refund by itself. It doesn't count in the order's refunded amount or payment status.

## When the refund job says a refund got no answer for a day

1. Find the payment at the provider by the order's id, and look at its refunds. If one has our refund's id as `refund_id` in its metadata, the worker settles ours by itself within a minute.
2. If there is none, ask the provider's support whether the first try can still go through. Only when it can't, make the refund there by hand, for the same amount, with `tenant_id`, `order_id` and `refund_id` as metadata. The worker finds it and settles ours.
3. Never mark ours failed while the outcome isn't known: staff could then give the money back twice.

## As built at M4

- [`OrderRefunding`](../../apps/api/src/Demo.Features/Ordering/OrderRefunding.cs) works out the amounts, [`RefundDesk`](../../apps/api/src/Demo.Features/Ordering/RefundDesk.cs) records and sends, [`RefundSettling`](../../apps/api/src/Demo.Data/Payments/RefundSettling.cs) settles for the API, the worker and the webhook, and [`RefundsJob`](../../apps/api/src/Demo.Jobs/RefundsJob.cs) sends again.
- Refunding needs `orders.refund`, and platform support can never do it.

## As built at M5

- The dashboard and the reports count a refund on its own trading day ([C6](c6-reporting-pipeline.md)).
- Erasing a customer empties the notes of their refunds. Money still on its way goes on, without a receipt by email.

## As built at M7

- Giving back a combo gives back as many of each part as are left, up to the number asked. A part can also go back alone, for its share of the combo's price ([ADR-0021](../adr/0021-combos.md)).
