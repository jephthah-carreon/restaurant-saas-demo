# D3 Realtime

How a saved change reaches the pages that show it. The message is only a prompt: the page then reads the data again over the normal API, with the normal checks.

**Decisions:** D11.1, D3.2, D8.3, [ADR-0007](../adr/0007-signalr-and-a-transactional-outbox.md)
**Key:** solid arrow = request or push · dashed arrow = response

```mermaid
sequenceDiagram
    actor K as Kitchen
    participant B as Back-office SPA
    participant S as Storefront SPA
    participant A as API and its hubs
    participant D as SQL Server
    participant X as Outbox dispatcher (in the API)
    B->>A: Connect to /hubs/backoffice, session cookie
    B->>A: WatchOrders(store)
    alt No orders.read, or the store is outside the scope
        A-->>B: false, and the page says that live updates are off
    else
        A-->>B: true, joined the group of the store's orders
        B->>A: GET the orders, for what changed before it joined
    end
    S->>A: Connect to /hubs/storefront, no sign-in
    S->>A: WatchOrder(private token)
    A->>D: Find the order by the token's hash
    A-->>S: true, or false when there is none or it is finished
    K->>B: Start preparing
    B->>A: POST the order's new status
    A->>D: One transaction: the order, its history, its audit entry and an outbox message
    A-->>B: 200, the order + ETag
    A->>X: Wake up
    X->>D: Read the message, then the order as it is now
    par The store's staff
        X->>B: OrderChanged: number, status, ETag
        B->>A: GET the orders
        A-->>B: 200
    and The customer
        X->>S: OrderChanged: status
        S->>A: POST /orders/tracking with the token
        A-->>S: 200, the order for a customer
    end
    opt The order is finished
        X->>A: Stop following it on every connection
    end
```

## What keeps it right

- **Saved together.** The message is in the same transaction as the change, so a change that is rolled back announces nothing, and one that is saved is announced even when the API stops right after.
- **The worker's changes** arrive too. It can't wake the dispatcher, which looks by itself every 5 seconds.
- **A failed message** is tried again with growing waits, 10 times at most.
- **A page that was away** gets no old messages. It reads again once it is connected, and every 30 seconds anyway on the order board and the tracking page.
- **Losing access closes the connection:** signing out, a changed role or stores, or an ended support session. A check every 30 seconds finds what nothing else noticed.

| Hub                | Who                        | Listens to              | Hears                            |
| ------------------ | -------------------------- | ----------------------- | -------------------------------- |
| `/hubs/backoffice` | Staff and support sessions | One store's orders      | An order is new or changed       |
| `/hubs/storefront` | Anyone                     | One order, by its token | The order changed                |
| `/hubs/storefront` | Anyone                     | One store's menu        | The menu, hours or taxes changed |
| `/hubs/storefront` | Anyone                     | The restaurant's stores | The list of stores changed       |

## As built at M4

- All of the above, in [`Demo.Api/Realtime`](../../apps/api/src/Demo.Api/Realtime) and [`Demo.Data/Messaging`](../../apps/api/src/Demo.Data/Messaging). In the apps only `src/lib/realtime` and [`packages/ui/src/lib/realtime`](../../packages/ui/src/lib/realtime) may import SignalR.
- **Limits:** open connections per address and in all, 30 calls a minute for each connection, 8 KB for each message. A customer connection that follows no order is closed 15 minutes after its last call, and the page connects again when it is used. The storefront uses a web socket or nothing.
- **One API instance.** A second one would need a SignalR backplane.
- **Not on the staff hub yet:** sold-out changes. The menu page reads those when it is opened or used.
