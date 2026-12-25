# ADR-0021: Combos: a menu item made of menu items, with its price on the parts

- **Status:** Accepted
- **Date:** 2026-12-25
- **References:** D9.3, D14.2, D12.1, D12.2

## Context

A combo sells several dishes for one price: a burger with a side and a drink. The customer chooses each part and its own options, such as no pickles. The parts can be taxed differently: in some places a canned drink has a rate of its own. Staff must be able to give back one part, and an owner wants to know both how many combos and how many burgers were sold. [ADR-0019](0019-menu-model.md) left combos for later. This record adds to it and replaces nothing in it.

## Decision

**A combo is a menu item of kind `Combo`. Its modifier options link to the menu items it is made of, and in an order its price is kept on the parts, each with its share.**

- **Menu:** `MenuItem.Kind` is `Standard` or `Combo`, set when the item is added. `ModifierOption.LinkedMenuItemId` names the item an option stands for. The item brings its own choices, tax category and stock. A part the combo always has is a required group with one option.
- **Orders:** a combo is one `OrderLine` with a child line for each part (`ParentLineId`). The combo's price is shared over the parts by what each costs alone at that store, with largest-remainder rounding ([ADR-0014](0014-money-in-minor-units.md)). What a choice adds stays with its part. The combo's own line holds only money that belongs to no part, which is usually nothing.
- **Tax:** each part is taxed on its share, by its own category.
- **Refunds:** a combo goes back with the parts that are left of it, or one part goes back alone.
- **Reports** count a combo as the items in it, or as one product when asked. Both come to the same net sales.
- **Offer:** `MenuItem.MealUpgradeComboId` names the combo to offer when the item is bought alone. The storefront asks once for each item in a visit, after the item is in the cart.

[C4](../diagrams/c4-menu-tables.md) and [C5](../diagrams/c5-order-tables.md) draw the tables.

## Options considered

- **A combo as a menu item with linked options (chosen).** Prices, photos, categories, store overrides, stock and the item page work for combos without a second version of each. The groups and their limits are the ones that customers and staff know.
- **Tables of its own for combos.** Clearer names, but each of those features would be built twice, and a cart would have two kinds of things in it.
- **A discount on separate dishes.** Tax and refunds come for free. But the customer never sees one thing with one price, and a discount rule has to find the dishes that belong together.
- **The price on the combo's line, with the parts at zero.** Simple to show. But one line can't be taxed at two rates, and giving back a drink would need the split anyway.

## Trade-offs

- **The combo's line in the table says 0.** Whoever reads the table has to add the parts. In return, every sum of money over order lines is right without knowing about combos: tax, discounts, what was given back and sales. Counting how many were sold, and giving a combo back, do have to know.
- **The share is worked out for one combo, then multiplied,** so that one of several can be given back exactly. A cent can fall on another part than it would over the whole line.
- **A part's share isn't a price anyone set.** Screens and emails show the combo's price, and a share only when that part goes back alone.
- **A group with linked options serves combos only,** and an item can't be turned into a combo later. Someone adds a new one.

## Consequences

- An item that sells out also sells out in its combos. A combo whose required group has nothing left is sold out.
- In the API, a placed order's combo line has the price of the whole and each part its share. A client that adds up those lines must leave the parts out.
- A POS or a kiosk can sell combos and make the offer from the same menu data.
- Revisit this if a combo has to contain another combo, or if a combo's price should depend on the day or the time.
