# ADR-0007: SignalR and a transactional outbox for realtime updates

- **Status:** Accepted
- **Date:** 2026-12-25
- **References:** D11.1, D3.2, D3.3, D8.3, R5

## Context

A paid order has to show up in the kitchen within seconds, and a customer wants to see it move without reloading. Orders change in many places: checkout, the payment provider's webhook, staff, refunds and jobs in another process. A message sent before its change is saved can announce something that never happened, and one sent after it is lost when the process stops in between. Anyone can open a storefront, so its connections must not cost much or show anyone else's order.

## Decision

**A change is announced by a row in an outbox table, saved in the same transaction as the change. A dispatcher in the API reads the outbox and pushes a short prompt over SignalR, and the page then reads the data again over the normal API.** [D3](../diagrams/d3-realtime.md) draws it.

- **The outbox:** [`ChangeAnnouncingInterceptor`](../../apps/api/src/Demo.Data/Messaging/ChangeAnnouncingInterceptor.cs) adds a message to `ops.OutboxMessage` for every order that is saved, and for whatever changes a storefront menu, so no feature has to remember it. A message says which record changed, not how.
- **The dispatcher** runs in the API, where the connections are. A save in the API wakes it, and it looks every 5 seconds for retries and for what the worker saved. A failed message is tried again with growing waits, 10 times at most. A SQL application lock keeps it to one runner.
- **Two hubs:** `/hubs/backoffice` needs a staff or support session, and `/hubs/storefront` needs none. The server checks every request to listen: staff need `orders.read` and the store in their scope, and a customer needs the private token of the order. The token is never part of a group's name.
- **Losing access ends the connection.** Signing out or a changed role closes it, and a check every 30 seconds catches what no message said. The page connects again and is checked again.
- **Messages can be lost, and nothing breaks.** They aren't kept for a page that was away. A page reads everything again when it reconnects, and the order board and the tracking page also read every 30 seconds.
- **Limits:** a number of open connections per address and in all, 30 calls a minute for each connection, and 8 KB for each message. A customer connection that follows no order is closed 15 minutes after its last call, and the page connects again when it is used.

## Options considered

- **Outbox and SignalR prompts (chosen).** Nothing is announced that wasn't saved, and what a page may see is decided in one place, the API it reads from.
- **Sending from the handler after the save.** Less code, but a crash in between loses the message, and every new handler can forget it. The worker has no connections to send on.
- **Sending the whole record.** Saves a request, but every message would need the reader's permissions applied, and messages that arrive out of order would show old data.
- **Polling only.** The simplest, and still the fallback. Fast enough polling for a kitchen would mean constant requests from every open page.
- **Server-Sent Events.** Enough for one-way prompts. SignalR adds the calls to join and leave, groups and reconnecting, which would have to be written by hand.
- **A message broker.** Would win with several services. With one database it adds a system to run and still needs the outbox.

## Trade-offs

- Each change costs one more row and one more read for each open page.
- Changes saved by the worker can take up to 5 seconds to show.
- A message can be handled twice, so handlers must bear that. Prompts do.
- With one API instance the groups live in its memory. That is all the demo needs.

## Consequences

- A new kind of live page adds a message type, a handler and a group, and no transport code.
- Tests drive the dispatcher against a real database, and pages against a stand-in connection.
- Sold-out changes reach customers' menus live. The staff's own menu page reads them when it is opened or used, because no message on the staff hub carries them yet.
- Running a second API instance needs a SignalR backplane, such as Azure SignalR Service. Without one, only the pages connected to the instance that holds the lock would hear anything.
- Revisit when one API instance is no longer enough, or when a service outside this repository needs the messages.
