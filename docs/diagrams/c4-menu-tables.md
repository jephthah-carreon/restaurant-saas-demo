# C4 Menu tables

The tables behind a menu, without the standard columns, and what each store may change. [C1](c1-erd.md) has every table and column.

**Decisions:** D9.3, D9.1, [ADR-0019](../adr/0019-menu-model.md)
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
5. Mark a dish as sold out when a required group has too few options left.
6. Leave out groups and categories with nothing in them.

## As built at M3

All of the above. A sold-out row names either a dish or an option, never both. A dish has an uploaded photo, a preset picture or neither. Combos (M7) add a link from an option to a dish. A dish can name the combo to offer when it is bought alone (`MealUpgradeComboId`).
