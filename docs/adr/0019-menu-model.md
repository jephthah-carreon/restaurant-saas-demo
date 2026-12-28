# ADR-0019: Menu model: a master menu with store overrides

- **Status:** Accepted; combos were added by [ADR-0021](0021-combos.md)
- **Date:** 2026-12-23
- **References:** D9.3, D14.2, R11

## Context

A restaurant with several stores sells mostly the same dishes everywhere, but a store may charge more, leave a dish out, or run out of it tonight. Owners want to change a dish once. Store managers may change only their own stores. Reports need to compare one dish across stores. Later, menus may differ by time of day or by channel, and combos sell several dishes as one.

## Decision

**One master menu per restaurant, with small rows per store for what that store does differently, and one resolver that combines them.**

- **Master menu:** `Menu` (one per restaurant for now), `Category`, `MenuItem`, and reusable `ModifierGroup`s with their `ModifierOption`s. A dish can be in several categories. A size is a modifier group with a required choice.
- **Per store:** `StoreMenuItem` (own price, hidden, own place) and `StoreModifierOption` (own price, hidden). An empty value means the master's value applies.
- **Sold out** is a table of its own, `StoreSoldOut`, with an optional end time, so a cook marking a dish never collides with a manager editing its price.
- **One resolver:** [`MenuResolver`](../../apps/api/src/Demo.Features/Menus/MenuResolver.cs) answers what a store sells at a moment. The storefront shows its answer, and orders will be priced from it. A dish whose required choice has too few options left counts as sold out.
- **Archive, never delete:** archived rows keep their ids, so orders and reports still find them.
- Changes are live at once. There is no draft or publish step.

[C4](../diagrams/c4-menu-tables.md) draws the tables.

**Not built yet:** combos (M7), where a modifier option links to another dish, and menus by time of day or channel, which would add rows to `Menu` and change only the resolver.

## Options considered

- **Master menu with store rows (chosen).** One identity per dish across stores, and a manager's permission check is simply the store on the row. Square works this way, and larger restaurant groups on Toast do too.
- **A full copy per store.** Simple to read, but a new dish means an edit per store, and reports need an extra id to match the copies.
- **Named menus assigned to stores.** Fits time of day and channels, but one different price would need another menu. The `Menu` table leaves room for it.

## Trade-offs

- Nobody can read a store's menu from one table; every reader has to go through the resolver.
- A modifier's price can't depend on the chosen size.
- Without drafts, a mistake is live until someone fixes it. The audit log shows who changed what.

## Consequences

- The storefront, and later ordering, can't disagree about a price, because both ask the resolver.
- An override that equals the master's price stays when the master changes. The store page shows both prices.
- Combos in M7 may need a record that supersedes this one.
