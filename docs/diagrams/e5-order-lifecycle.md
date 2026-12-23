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
    AwaitingPayment --> Expired: Job, unpaid after 30 minutes
    AwaitingPayment --> Cancelled: Staff, or the customer pays for a changed cart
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
    Paid --> PartiallyRefunded: Refund webhook, part of the total
    Paid --> Refunded: Refund webhook, all of it
    PartiallyRefunded --> PartiallyRefunded: Another part
    PartiallyRefunded --> Refunded: The rest
```

Rules the diagram doesn't draw:

- **The kitchen sees an order from Paid on.** A declined card leaves it awaiting payment, for another try on the same payment.
- **Expired and cancelled orders** give back the pickup slot and the promo use. Expired ones stay out of reports.
- **Once preparing, an order can't be cancelled,** only refunded.
- **Every change names the status it expects.** A change that isn't in the diagram, and one that somebody else made first, each answer 409 with their own code. Asking for the status an order already has answers 200.
- **Every change is kept** in an append-only history: from, to, when and who.

## As built at M3

Nothing yet. Orders and payments arrive at M4, and this is the design they start from.
