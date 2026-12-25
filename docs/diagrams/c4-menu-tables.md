# C4 Menu tables

The tables behind a menu, without the standard columns, and what each store may change. [C1](c1-erd.md) has every table and column.

**Decisions:** D9.3, D9.1, D14.2, [ADR-0019](../adr/0019-menu-model.md), [ADR-0021](../adr/0021-combos.md)
**Key:** yellow = shared by all stores · blue = one store's own rows · grey = tables outside the menu · `"null"` = nullable column

```mermaid
erDiagram
    classDef master fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef store fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef other fill:#DDDDD8,stroke:#A8A8A0,color:#434339

    Menu {
        nvarchar Name "one per restaurant"
    }
    Category {
        nvarchar Name
        int SortOrder
        datetime2 ArchivedAtUtc "null"
    }
    CategoryItem {
        int SortOrder
    }
    MenuItem {
        varchar Kind "Standard or Combo"
        nvarchar Name
        nvarchar Description "null"
        decimal BasePrice
        nvarchar DietaryTags
        nvarchar PresetImageKey "null"
        datetime2 ArchivedAtUtc "null"
    }
    MenuImage {
        int SmallWidth
        int LargeWidth
        datetime2 UnusedSinceUtc "null"
    }
    MenuItemModifierGroup {
        int SortOrder
        int MinSelections "null"
        int MaxSelections "null"
    }
    ModifierGroup {
        nvarchar Name
        nvarchar KitchenName "null"
        int MinSelections
        int MaxSelections "null"
        int FreeSelections
        datetime2 ArchivedAtUtc "null"
    }
    ModifierOption {
        nvarchar Name
        decimal PriceDelta
        bit IsDefault
        int SortOrder
        datetime2 ArchivedAtUtc "null"
    }
    StoreMenuItem {
        decimal Price "null"
        bit IsHidden
        int SortOrder "null"
    }
    StoreModifierOption {
        decimal PriceDelta "null"
        bit IsHidden
    }
    StoreSoldOut {
        uniqueidentifier MenuItemId "null"
        uniqueidentifier ModifierOptionId "null"
        datetime2 UntilUtc "null"
    }
    Store {
        nvarchar Name
    }
    TaxCategory {
        varchar Kind
    }

    Menu ||--o{ Category : has
    Category ||--o{ CategoryItem : lists
    MenuItem ||--o{ CategoryItem : "is in"
    MenuImage |o--o{ MenuItem : pictures
    MenuItem ||--o{ MenuItemModifierGroup : offers
    ModifierGroup ||--o{ MenuItemModifierGroup : "is used by"
    ModifierGroup ||--o{ ModifierOption : has
    TaxCategory ||--o{ MenuItem : taxes
    TaxCategory |o--o{ ModifierOption : taxes
    MenuItem |o--o{ ModifierOption : "is a part as"
    MenuItem |o--o{ MenuItem : "is offered as the meal of"
    MenuItem ||--o{ StoreMenuItem : "changed by"
    ModifierOption ||--o{ StoreModifierOption : "changed by"
    MenuItem |o--o{ StoreSoldOut : "runs out in"
    ModifierOption |o--o{ StoreSoldOut : "runs out in"
    Store ||--o{ StoreMenuItem : sets
    Store ||--o{ StoreModifierOption : sets
    Store ||--o{ StoreSoldOut : marks

    class Menu,Category,CategoryItem,MenuItem,MenuImage,MenuItemModifierGroup,ModifierGroup,ModifierOption master
    class StoreMenuItem,StoreModifierOption,StoreSoldOut store
    class Store,TaxCategory other
```

How [`MenuResolver`](../../apps/api/src/Demo.Features/Menus/MenuResolver.cs) turns them into one store's menu:

1. Leave out archived rows, and what the store hides.
2. Take the store's price and place where it has one, otherwise the master's.
3. Take a dish's own limits for a modifier group where it has them, otherwise the group's.
4. Mark what is sold out now. A mark without an end time lasts until someone removes it.
5. Give each part of a combo the choices, tags and stock of its own item. A part whose item is hidden or archived is left out.
6. Mark a dish as sold out when a required group has too few options left.
7. Leave out groups and categories with nothing in them.
8. Say which meal to offer with an item, while that combo is on the menu, is in stock and has the item in stock.

## As built at M3

All of the above, except combos and the meal to offer (M7). A sold-out row names either a dish or an option, never both. A dish has an uploaded photo, a preset picture or neither.

## As built at M7

- A combo is a menu item with `Kind` Combo, and its options link to the items it is made of (`LinkedMenuItemId`). A database check keeps a linked option without a tax category of its own, since the part is taxed as the item it is.
- `MealUpgradeComboId` names the combo to offer when an item is bought alone. The API accepts only a combo that has the item as an option, and archiving the combo ends the offer.
