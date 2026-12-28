# C5 Order tables

The tables behind orders, payments, refunds and deliveries, without the standard columns. [C1](c1-erd.md) has every table and column, and [E5](e5-order-lifecycle.md) the states.

**Decisions:** D9.4, D9.5, D10.1, D10.4, D25.2, D25.3, D1.10, D9.3, [ADR-0021](../adr/0021-combos.md)
**Key:** yellow = the order as it was sold, never changed by the menu · blue = money taken and given back · green = delivery · grey = tables outside the order · `"null"` = nullable column

```mermaid
erDiagram
    classDef sold fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef money fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef delivery fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef other fill:#DDDDD8,stroke:#A8A8A0,color:#434339

    Order {
        int Number "per store and trading day"
        date BusinessDate
        varchar Source "Web, Pos or Kiosk"
        varchar Type "Pickup, Delivery or DineIn"
        varchar Status
        varchar PaymentStatus
        char Currency
        bit PricesIncludeTax
        bigint SubtotalMinor
        bigint ChargesMinor
        bigint DiscountMinor
        bigint TaxMinor
        bigint TipMinor
        bigint TotalMinor
        bigint RefundedMinor
        nvarchar CustomerName "null"
        nvarchar CustomerEmail "null"
        datetime2 PickupAtUtc "null"
        binary TrackingTokenHash "null"
        datetime2 DetailsErasedAtUtc "null"
    }
    OrderLine {
        varchar Kind "item, combo, combo part, delivery fee or surcharge"
        nvarchar Name
        int Quantity
        bigint UnitPriceMinor
        bigint TotalMinor
        bigint DiscountMinor
        decimal SurchargePercent "surcharge lines only"
    }
    OrderLineOption {
        nvarchar Name
        bigint PriceMinor
    }
    OrderTax {
        varchar Code
        nvarchar Name
        decimal Rate
        bigint TaxableMinor
        bigint TaxMinor
    }
    OrderLineTax {
        bigint TaxableMinor
        bigint TaxMinor
    }
    OrderDiscount {
        varchar Kind "promo code or comp"
        nvarchar Code "null"
        nvarchar Reason "null"
        bigint AmountMinor
    }
    OrderStatusChange {
        varchar From "null"
        varchar To
        datetime2 AtUtc
        varchar ActorType
    }
    Payment {
        varchar Provider
        varchar ProviderPaymentId "null"
        bigint AmountMinor
        varchar Status
        varchar CardBrand "null"
        char CardLast4 "null"
        datetime2 PaidAtUtc "null"
    }
    Refund {
        varchar ProviderRefundId "null"
        bigint AmountMinor
        bigint TipMinor
        bigint TaxMinor
        varchar Status
        varchar Reason
        nvarchar Note "null"
        date BusinessDate
        datetime2 SentAtUtc "null"
    }
    RefundLine {
        int Quantity
        bigint AmountMinor
        bigint TaxMinor
    }
    RefundLineTax {
        bigint TaxMinor
    }
    DeliveryJob {
        varchar Provider "Manual"
        varchar Status
        datetime2 OutAtUtc "null"
        datetime2 DeliveredAtUtc "null"
    }
    Customer {
        nvarchar Email "null"
        binary EmailHash "null"
        int OrderCount
    }
    PromoCode {
        varchar Code
        int Percent "null"
        bigint AmountMinor "null"
        int MaxUses "null"
    }
    Store {
        nvarchar Name
    }
    MenuItem {
        nvarchar Name
    }
    PaymentAccount {
        varchar Market
        varchar Provider
        varchar SecretKeyRef "a name, not the key"
    }

    Store ||--o{ Order : takes
    Customer |o--o{ Order : places
    Order ||--o{ OrderLine : has
    OrderLine |o--o{ OrderLine : "combo parts"
    OrderLine ||--o{ OrderLineOption : with
    MenuItem |o--o{ OrderLine : "was sold as"
    Order ||--o{ OrderTax : owes
    OrderLine ||--o{ OrderLineTax : "its share"
    OrderTax ||--o{ OrderLineTax : "split over"
    Order ||--o{ OrderDiscount : gets
    PromoCode |o--o{ OrderDiscount : gives
    Order ||--o{ OrderStatusChange : "went through"
    Order ||--o{ Payment : "paid by"
    Order ||--o{ Refund : "given back by"
    Payment ||--o{ Refund : "goes back to"
    Refund ||--o{ RefundLine : of
    OrderLine ||--o{ RefundLine : "given back in"
    RefundLine ||--o{ RefundLineTax : with
    OrderTax ||--o{ RefundLineTax : "given back in"
    Order ||--o{ DeliveryJob : "brought by"

    class Order,OrderLine,OrderLineOption,OrderTax,OrderLineTax,OrderDiscount,OrderStatusChange sold
    class Payment,Refund,RefundLine,RefundLineTax money
    class DeliveryJob delivery
    class Customer,PromoCode,Store,MenuItem,PaymentAccount other
```

`PaymentAccount` has no link: a payment runs on the account of the restaurant's market.

- **An order is a copy.** Names, prices, choices, tax rates and the store's tax number are written down as they were sold. The link to a dish is there for reports only.
- **Amounts are whole cents** (`bigint`), in the order's one currency. A database check keeps the total equal to its parts. Menu prices are decimals ([ADR-0014](../adr/0014-money-in-minor-units.md)).
- **Charges are lines too,** so one way of taxing and refunding covers dishes, delivery fees and surcharges.
- **Shares add up.** The line shares of a tax or a discount come to exactly the order's amount, and refunds are taken from those shares.
- **Links inside an order include the order,** so a refund can't point at another order's payment or lines.
- **The customer's details** stand in nullable columns, so they can be emptied while the items, amounts and taxes stay.
- **Lines, choices, taxes, history and refund lines are written once.** Only a comp on an unpaid order works the amounts out again.

## As built at M4

All of the above, and nothing fills these yet:

- **POS and kiosk orders** (later), and orders from outside channels (`ExternalSource`, `ExternalId`).
- **Delivery partners:** the store delivers its own orders (`Manual`). The columns for a courier, its fees and its tracking page wait.

## As built at M5

- `Order.DetailsErasedAtUtc` says when the customer's name, contacts, address and both link hashes were emptied, by hand or by the clean-up job ([`CustomerErasing`](../../apps/api/src/Demo.Data/Customers/CustomerErasing.cs)). Amounts, lines, taxes and payments stay.
- A refund keeps its local hour beside its trading day, and an order email its order's id, so erasing finds it.
- Orders and lines have a columnstore index for the reports ([C6](c6-reporting-pipeline.md)).

## As built at M7

- A combo is a line with a line for each part. Its price is on the parts, each with its share, so its own line holds only money that belongs to no part. Every sum of money over the lines stays right.
- A part's line has the name of the combo's option, such as "Large fries", and points to the item it is.
- A combo goes back with the parts that are left of it, and a part can go back alone.
