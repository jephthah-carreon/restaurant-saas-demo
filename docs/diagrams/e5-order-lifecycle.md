# E5 Order lifecycle

The states an order goes through, and who moves it. Payment has a status of its own, so a refund never moves an order on the kitchen's board.

**Decisions:** D9.4, D10.3, D10.4, D5.2, D11.1
**Key:** arrow = a change of status, with who or what makes it · `[*]` = start or end

```mermaid
stateDiagram-v2
    state "Awaiting payment" as AwaitingPayment
    state "Out for delivery" as OutForDelivery

    [*] --> AwaitingPayment: Customer taps Pay (holds the pickup slot and promo use)
    AwaitingPayment --> Paid: Payment webhook, amount and currency match
    AwaitingPayment --> Expired: Job, unpaid after 30 minutes or at its pickup time
    AwaitingPayment --> Cancelled: Staff, the customer pays for a changed cart, or the payment could not be started
    Paid --> Preparing: Kitchen starts
    Paid --> Cancelled: Staff, with a full refund
    Preparing --> Ready: Kitchen finishes
    Ready --> Completed: Handed over (pickup, dine-in)
    Ready --> OutForDelivery: Driver leaves
    OutForDelivery --> Delivered: Driver arrives
    Completed --> [*]
    Delivered --> [*]
    Expired --> [*]
    Cancelled --> [*]
```

The payment status, on the same order:

```mermaid
stateDiagram-v2
    state "Partially refunded" as PartiallyRefunded

    [*] --> Unpaid
    Unpaid --> Paid: Payment webhook
    Paid --> PartiallyRefunded: A refund is through, part of the total
    Paid --> Refunded: A refund is through, all of it
    PartiallyRefunded --> PartiallyRefunded: Another part
    PartiallyRefunded --> Refunded: The rest
    Refunded --> PartiallyRefunded: A refund fails afterwards
    PartiallyRefunded --> Paid: A refund fails afterwards
    Refunded --> Paid: The only refund fails afterwards
```

Rules the diagram doesn't draw:

- **The kitchen sees an order from Paid on.** A declined card leaves it awaiting payment, for another try on the same payment.
- **A combo has no status of its own.** It moves with its order, like every other dish, and only its money can go back by part.
- **Expired and cancelled orders** give back the pickup slot and the promo use. Expired ones stay out of reports.
- **Once preparing, an order can't be cancelled,** only refunded.
- **A refund holds its amount from the start** and lets go of it when it fails. The payment status waits until the provider says the refund is through, in its answer or in a later message. Without an answer, a job sends the same refund again for 23 hours.
- **Money nobody asked for goes back by itself:** a payment that lands after the order ended, or after a discount replaced it, is marked unused and refunded by the same job. It never counts in the order's payment status.
- **Every change names the status it expects.** A change that isn't in the diagram, and one that somebody else made first, each answer 409 with their own code. Asking for the status an order already has answers 200.
- **Every change is kept** in an append-only history: from, to, when and who.

## As built at M4

- All of the above. [`OrderSteps`](../../apps/api/src/Demo.Platform/Ordering/OrderSteps.cs) has the steps staff can take, and [`Order`](../../apps/api/src/Demo.Platform/Ordering/Order.cs) refuses every other one. [E4](e4-checkout-and-payment.md) shows how an order gets paid, and [E6](e6-refunds.md) how money goes back.
- A paid order that gets a wrong amount or currency stays awaiting payment, with its payment marked as mismatched, until staff look at it. The app can't cancel or refund it: give the money back at the provider. Our payments fix the amount, so this shouldn't happen.
- Staff cancel an unpaid order from its details on the board. A paid one is cancelled with its refund.
