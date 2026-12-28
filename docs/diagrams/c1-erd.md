# C1 Data model (ERD)

Every table in the EF Core model, with its columns, keys and links. The diagram between the markers is generated from the model: [`ErdTests`](../../apps/api/tests/Demo.UnitTests/Data/ErdTests.cs) fails the build when it differs, so it always matches the code. After a model change, run the unit tests with `UPDATE_ERD=1` and commit this file.

**Decisions:** D9.1, D6.2, D6.4, D7.1, D7.5, D8.1, D8.2, D25.4, D10.1, D9.3, D10.5
**Key:** blue = `platform` schema · green = `identity` · yellow = `app` (tenant-owned) · red = `audit` · grey = `ops` · purple = `rpt` (reports) · `"null"` = nullable column · links are named by their foreign-key columns

Rules the diagram doesn't draw (D9.1): every table with a `TenantId` sits under row-level security, links between tenant-owned tables include `TenantId`, and their indexes lead with it. Keys are sequential GUIDs assigned in the app. Types are the SQL Server types without their lengths, and `UK` marks single-column unique keys only, so lengths and composite unique keys aren't checked here; the migrations hold them.

<!-- erd:start (generated from the EF model by ErdTests; do not edit) -->

```mermaid
erDiagram
    classDef app fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef audit fill:#F5B7B1,stroke:#C0817B,color:#5B1F1A
    classDef identity fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef ops fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    classDef platform fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef rpt fill:#C9B8F0,stroke:#8E7BC0,color:#33235C
    Category {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        uniqueidentifier MenuId FK
        nvarchar Name
        rowversion RowVersion
        int SortOrder
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    CategoryItem {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier CategoryId PK,FK
        uniqueidentifier MenuItemId PK,FK
        int SortOrder
    }
    Customer {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Email "null"
        binary EmailHash "null"
        datetime2 ErasedAtUtc "null"
        datetime2 FirstOrderAtUtc
        datetime2 LastOrderAtUtc
        bit MarketingConsent
        nvarchar Name "null"
        int OrderCount
        nvarchar Phone "null"
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    DeliveryJob {
        uniqueidentifier Id PK
        bigint ActualFeeMinor "null"
        nvarchar CourierName "null"
        nvarchar CourierPhone "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        datetime2 DeliveredAtUtc "null"
        varchar ExternalId "null"
        uniqueidentifier OrderId FK
        datetime2 OutAtUtc "null"
        varchar Provider
        bigint QuotedFeeMinor "null"
        rowversion RowVersion
        varchar Status
        uniqueidentifier TenantId FK
        nvarchar TrackingUrl "null"
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    Device {
        uniqueidentifier Id PK
        bit AllowCash
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        int IdleResetSeconds
        datetime2 LastSeenAtUtc "null"
        nvarchar Name
        datetime2 PairingCodeExpiresAtUtc "null"
        binary PairingCodeHash "null"
        varchar ReaderId "null"
        rowversion RowVersion
        varchar Status
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        varchar Type
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    Invite {
        uniqueidentifier Id PK
        datetime2 AcceptedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Email
        datetime2 ExpiresAtUtc
        uniqueidentifier MembershipId FK
        nvarchar NormalizedEmail
        datetime2 RevokedAtUtc "null"
        rowversion RowVersion
        uniqueidentifier TenantId FK
        binary TokenHash
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    Membership {
        uniqueidentifier Id PK
        bit AllStores
        datetime2 ArchivedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar DemoPersonaKey "null"
        nvarchar DisplayName
        uniqueidentifier RoleId FK
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        uniqueidentifier UserId FK "null"
    }
    MembershipStore {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier MembershipId PK,FK
        uniqueidentifier StoreId PK,FK
    }
    Menu {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Name
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    MenuImage {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        int LargeHeight
        int LargeWidth
        rowversion RowVersion
        int SmallHeight
        int SmallWidth
        uniqueidentifier TenantId FK
        datetime2 UnusedSinceUtc "null"
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    MenuItem {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        decimal BasePrice
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Description "null"
        nvarchar DietaryTags
        uniqueidentifier ImageId FK "null"
        varchar Kind
        uniqueidentifier MealUpgradeComboId FK "null"
        nvarchar Name
        nvarchar PresetImageKey "null"
        rowversion RowVersion
        uniqueidentifier TaxCategoryId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    MenuItemModifierGroup {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier MenuItemId PK,FK
        uniqueidentifier ModifierGroupId PK,FK
        int MaxSelections "null"
        int MinSelections "null"
        int SortOrder
    }
    ModifierGroup {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        int FreeSelections
        nvarchar KitchenName "null"
        int MaxSelections "null"
        int MinSelections
        nvarchar Name
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    ModifierOption {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bit IsDefault
        uniqueidentifier LinkedMenuItemId FK "null"
        uniqueidentifier ModifierGroupId FK
        nvarchar Name
        decimal PriceDelta
        rowversion RowVersion
        int SortOrder
        uniqueidentifier TaxCategoryId FK "null"
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    Order {
        uniqueidentifier Id PK
        nvarchar AddressCity "null"
        decimal AddressLatitude "null"
        nvarchar AddressLine1 "null"
        nvarchar AddressLine2 "null"
        decimal AddressLongitude "null"
        nvarchar AddressPostalCode "null"
        nvarchar AddressRegion "null"
        date BusinessDate
        bigint ChannelCommissionMinor "null"
        bigint ChargesMinor
        uniqueidentifier CheckoutKey "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        uniqueidentifier CreatedByMembershipId FK "null"
        char Currency
        nvarchar CustomerEmail "null"
        uniqueidentifier CustomerId FK "null"
        nvarchar CustomerName "null"
        nvarchar CustomerPhone "null"
        bigint DeliveryCostMinor "null"
        uniqueidentifier DemoSessionId "null"
        datetime2 DetailsErasedAtUtc "null"
        uniqueidentifier DeviceId FK "null"
        bigint DiscountMinor
        binary EmailTokenHash "null"
        varchar ExternalId "null"
        varchar ExternalSource "null"
        nvarchar Instructions "null"
        int LocalHour
        uniqueidentifier MenuId FK
        int Number
        varchar PaymentStatus
        datetime2 PickupAtUtc "null"
        datetime2 PlacedAtUtc
        bit PricesIncludeTax
        nvarchar ReceiptTitle "null"
        bigint RefundedMinor
        rowversion RowVersion
        varchar Source
        varchar Status
        uniqueidentifier StoreId FK
        bigint SubtotalMinor
        nvarchar TableNumber "null"
        nvarchar TaxId "null"
        nvarchar TaxIdLabel "null"
        bigint TaxMinor
        uniqueidentifier TenantId FK
        bigint TipMinor
        bigint TotalMinor
        binary TrackingTokenHash "null"
        varchar Type
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    OrderDiscount {
        uniqueidentifier Id PK
        bigint AmountMinor
        nvarchar Code "null"
        datetime2 CreatedAtUtc
        varchar Kind
        uniqueidentifier MembershipId FK "null"
        uniqueidentifier OrderId FK
        uniqueidentifier PromoCodeId FK "null"
        nvarchar Reason "null"
        uniqueidentifier TenantId FK
    }
    OrderLine {
        uniqueidentifier Id PK
        bigint DiscountMinor
        varchar Kind
        uniqueidentifier MenuItemId FK "null"
        nvarchar Name
        uniqueidentifier OrderId FK
        uniqueidentifier ParentLineId FK "null"
        int Quantity
        int SortOrder
        decimal SurchargePercent "null"
        uniqueidentifier TenantId FK
        bigint TotalMinor
        bigint UnitPriceMinor
    }
    OrderLineOption {
        uniqueidentifier Id PK
        uniqueidentifier ModifierOptionId FK
        nvarchar Name
        uniqueidentifier OrderLineId FK
        bigint PriceMinor
        int SortOrder
        uniqueidentifier TenantId FK
    }
    OrderLineTax {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier OrderLineId PK,FK
        uniqueidentifier OrderTaxId PK,FK
        uniqueidentifier OrderId FK
        bigint TaxMinor
        bigint TaxableMinor
        bigint UndiscountedMinor "null"
    }
    OrderStatusChange {
        uniqueidentifier Id PK
        uniqueidentifier ActorId "null"
        varchar ActorType
        datetime2 AtUtc
        varchar From "null"
        uniqueidentifier OrderId FK
        uniqueidentifier TenantId FK
        varchar To
    }
    OrderTax {
        uniqueidentifier Id PK
        varchar Code
        nvarchar Name
        uniqueidentifier OrderId FK
        decimal Rate
        int SortOrder
        bigint TaxMinor
        bigint TaxableMinor
        uniqueidentifier TenantId FK
    }
    Payment {
        uniqueidentifier Id PK
        bigint AmountMinor
        varchar CardBrand "null"
        char CardLast4 "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar Method "null"
        uniqueidentifier OrderId FK
        datetime2 PaidAtUtc "null"
        varchar Provider
        varchar ProviderPaymentId "null"
        rowversion RowVersion
        varchar Status
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    PromoCode {
        uniqueidentifier Id PK
        bigint AmountMinor "null"
        datetime2 ArchivedAtUtc "null"
        varchar Code
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        char Currency
        date EndsOn "null"
        int MaxUses "null"
        bigint MinimumMinor "null"
        int Percent "null"
        rowversion RowVersion
        date StartsOn "null"
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    Refund {
        uniqueidentifier Id PK
        bigint AmountMinor
        date BusinessDate
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        datetime2 FailedAtUtc "null"
        int LocalHour
        nvarchar Note "null"
        uniqueidentifier OrderId FK
        uniqueidentifier PaymentId FK
        varchar ProviderRefundId "null"
        varchar Reason
        rowversion RowVersion
        datetime2 SentAtUtc "null"
        varchar Status
        bigint TaxMinor
        uniqueidentifier TenantId FK
        bigint TipMinor
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    RefundLine {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier RefundId PK,FK
        uniqueidentifier OrderLineId PK,FK
        bigint AmountMinor
        uniqueidentifier OrderId FK
        int Quantity
        bigint TaxMinor
    }
    RefundLineTax {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier RefundId PK,FK
        uniqueidentifier OrderLineId PK,FK
        uniqueidentifier OrderTaxId PK,FK
        uniqueidentifier OrderId FK
        bigint TaxMinor
    }
    Role {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bit IsSystem
        nvarchar Name
        rowversion RowVersion
        varchar SystemKey "null"
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    RolePermission {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier RoleId PK,FK
        varchar PermissionKey PK
    }
    Store {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        int CloseoutHour
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Name
        int PreviousCloseoutHour "null"
        varchar PreviousTimeZone "null"
        rowversion RowVersion
        varchar Slug
        varchar Status
        varchar TaxMarket
        uniqueidentifier TenantId FK
        varchar TimeZone
        date TradingDayChangesOn "null"
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    StoreMenuItem {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bit IsHidden
        uniqueidentifier MenuItemId FK
        decimal Price "null"
        rowversion RowVersion
        int SortOrder "null"
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    StoreModifierOption {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bit IsHidden
        uniqueidentifier ModifierOptionId FK
        decimal PriceDelta "null"
        rowversion RowVersion
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    StoreOpeningPeriod {
        uniqueidentifier Id PK
        time ClosesAt
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar Day
        time OpensAt
        rowversion RowVersion
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    StoreOrderingSettings {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bit KioskDineIn
        bit KioskPickup
        int OrdersPerSlot
        bit PosDineIn
        bit PosPickup
        int PrepMinutes
        rowversion RowVersion
        int SlotMinutes
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        bit WebDelivery
        bit WebPickup
        bit WebScheduledPickup
        bit WebTable
    }
    StorePaymentSettings {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        bigint DeliveryFeeMinor
        bit KioskCard
        bit PosCard
        bit PosCash
        rowversion RowVersion
        uniqueidentifier StoreId FK
        nvarchar SurchargeDates
        nvarchar SurchargeName "null"
        bit SurchargeOnSundays
        decimal SurchargePercent
        uniqueidentifier TenantId FK
        nvarchar TipPercentages
        bit TipsEnabled
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        bit WebCard
        bit WebWallets
    }
    StoreSoldOut {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        uniqueidentifier MenuItemId FK "null"
        uniqueidentifier ModifierOptionId FK "null"
        rowversion RowVersion
        uniqueidentifier SetByMembershipId FK "null"
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UntilUtc "null"
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    StoreTable {
        uniqueidentifier Id PK
        datetime2 ArchivedAtUtc "null"
        int CodeNumber
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Name
        rowversion RowVersion
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    TaxCategory {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar Kind
        nvarchar Name
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    TaxComponent {
        uniqueidentifier Id PK
        nvarchar AppliesTo
        date CheckedOn "null"
        varchar Code
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        date EffectiveFrom
        date EffectiveUntil "null"
        nvarchar Name
        decimal Rate
        rowversion RowVersion
        int SortOrder
        nvarchar SourceUrl "null"
        uniqueidentifier StoreId FK
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    TaxProfile {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar ReceiptTitle
        rowversion RowVersion
        uniqueidentifier StoreId FK
        nvarchar TaxId "null"
        nvarchar TaxIdLabel "null"
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        int Version
    }
    TenantSettings {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        int KeepOrderDetailsDays "null"
        bit RequireStaffMfa
        rowversion RowVersion
        uniqueidentifier TenantId FK,UK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    AuditLog {
        uniqueidentifier Id PK
        varchar Action
        uniqueidentifier ActorId "null"
        nvarchar ActorName
        varchar ActorType
        tinyint ChainVersion
        nvarchar Changes "null"
        uniqueidentifier DemoSessionId "null"
        nvarchar EntityKey "null"
        varchar EntityType "null"
        binary Hash
        varchar IpAddress "null"
        varchar KeyId
        datetime2 OccurredAtUtc
        binary PrevHash
        nvarchar Reason "null"
        bigint Seq
        uniqueidentifier SupportSessionId "null"
        uniqueidentifier TenantId "null"
        varchar TraceId "null"
        nvarchar UserAgent "null"
        uniqueidentifier UserId "null"
    }
    User {
        uniqueidentifier Id PK
        int AccessFailedCount
        nvarchar ConcurrencyStamp "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar Email "null"
        bit EmailConfirmed
        bit IsDemoPersona
        bit LockoutEnabled
        datetimeoffset LockoutEnd "null"
        nvarchar NormalizedEmail UK "null"
        nvarchar NormalizedUserName UK "null"
        nvarchar PasswordHash "null"
        nvarchar PhoneNumber "null"
        bit PhoneNumberConfirmed
        rowversion RowVersion
        nvarchar SecurityStamp "null"
        bit TwoFactorEnabled
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        nvarchar UserName "null"
    }
    UserClaim {
        int Id PK
        nvarchar ClaimType "null"
        nvarchar ClaimValue "null"
        uniqueidentifier UserId FK
    }
    UserLogin {
        nvarchar LoginProvider PK
        nvarchar ProviderKey PK
        nvarchar ProviderDisplayName "null"
        uniqueidentifier UserId FK
    }
    UserPasskey {
        varbinary CredentialId PK
        nvarchar Data
        uniqueidentifier UserId FK
    }
    UserToken {
        uniqueidentifier UserId PK,FK
        nvarchar LoginProvider PK
        nvarchar Name PK
        nvarchar Value "null"
    }
    IdempotencyKey {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier Key PK
        uniqueidentifier ClaimId
        datetime2 CreatedAtUtc
        uniqueidentifier OrderId "null"
        binary RequestHash
        varbinary Response "null"
    }
    JobRun {
        uniqueidentifier Id PK
        datetime2 EndedAtUtc "null"
        nvarchar Error "null"
        int IntervalSeconds
        varchar Job
        datetime2 StartedAtUtc
        varchar Status
    }
    OutboxMessage {
        uniqueidentifier Id PK
        int Attempts
        datetime2 CreatedAtUtc
        datetime2 DeadAtUtc "null"
        nvarchar LastError "null"
        varchar MessageType
        datetime2 NextAttemptAtUtc
        nvarchar Payload
        datetime2 ProcessedAtUtc "null"
        uniqueidentifier TenantId "null"
        varchar TraceId "null"
    }
    OutgoingEmail {
        uniqueidentifier Id PK
        int Attempts
        datetime2 CreatedAtUtc
        bit Demo
        nvarchar HtmlBody "null"
        nvarchar LastError "null"
        datetime2 NextAttemptAtUtc
        uniqueidentifier OrderId "null"
        varchar ProviderMessageId "null"
        varchar Sender "null"
        datetime2 SentAtUtc "null"
        varchar Status
        nvarchar Subject
        uniqueidentifier TenantId FK
        nvarchar TextBody
        nvarchar To
    }
    PasswordReset {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        datetime2 ExpiresAtUtc
        uniqueidentifier TenantId FK
        binary TokenHash
        datetime2 UsedAtUtc "null"
        uniqueidentifier UserId FK
    }
    ProcessedWebhook {
        varchar Provider PK
        varchar ExternalEventId PK
        binary PayloadHash
        datetime2 ReceivedAtUtc
    }
    UserSession {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        nvarchar Device
        datetime2 ExpiresAtUtc
        datetime2 LastSeenAtUtc
        uniqueidentifier MembershipId FK
        datetime2 RevokedAtUtc "null"
        uniqueidentifier TenantId FK
    }
    DemoSlot {
        varchar Slug PK
        datetime2 ClaimedAtUtc "null"
        datetime2 LastUsedAtUtc "null"
        datetime2 ReleasedAtUtc "null"
        uniqueidentifier TenantId FK,UK "null"
    }
    PaymentAccount {
        uniqueidentifier Id PK
        varchar ApiVersion
        char Currency
        varchar Market UK
        varchar Mode
        varchar Provider
        varchar ProviderAccountId
        varchar SecretKeyRef
        varchar WebhookSecretRef
    }
    Plan {
        varchar Key PK
        int MaxDevices
        int MaxStaff
        int MaxStores
        nvarchar Name
        int SortOrder
    }
    PlatformUser {
        uniqueidentifier Id PK
        int AccessFailedCount
        nvarchar ConcurrencyStamp "null"
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        nvarchar DisplayName
        nvarchar Email "null"
        bit EmailConfirmed
        bit IsDemo
        bit LockoutEnabled
        datetimeoffset LockoutEnd "null"
        nvarchar NormalizedEmail UK "null"
        nvarchar NormalizedUserName UK "null"
        nvarchar PasswordHash "null"
        nvarchar PhoneNumber "null"
        bit PhoneNumberConfirmed
        rowversion RowVersion
        nvarchar SecurityStamp "null"
        bit TwoFactorEnabled
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        nvarchar UserName "null"
    }
    PlatformUserPasskey {
        varbinary CredentialId PK
        nvarchar Data
        uniqueidentifier UserId FK
    }
    PlatformUserToken {
        uniqueidentifier UserId PK,FK
        nvarchar LoginProvider PK
        nvarchar Name PK
        nvarchar Value "null"
    }
    SupportSession {
        uniqueidentifier Id PK
        nvarchar AdminName
        datetime2 ChangesAllowedAtUtc "null"
        datetime2 EndedAtUtc "null"
        varchar EndedBy "null"
        datetime2 ExpiresAtUtc
        binary HandoffCodeHash UK "null"
        datetime2 HandoffExpiresAtUtc "null"
        datetime2 LastSeenAtUtc
        uniqueidentifier PlatformUserId FK
        nvarchar Reason
        datetime2 StartedAtUtc
        uniqueidentifier TenantId FK
    }
    Tenant {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        char Currency
        datetime2 DeletedAtUtc "null"
        nvarchar DisabledFeatures
        bit IsSeeded
        varchar Market
        nvarchar Name
        varchar PlanKey FK
        rowversion RowVersion
        varchar Slug UK
        varchar Status
        varchar TimeZone
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        uniqueidentifier VisitorId UK "null"
    }
    TenantHost {
        uniqueidentifier Id PK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar Host UK
        bit IsPrimary
        rowversion RowVersion
        uniqueidentifier TenantId FK
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
        datetime2 VerifiedAtUtc "null"
    }
    TenantNotice {
        uniqueidentifier Id PK
        nvarchar AdminName
        bit ChangesAllowed
        datetime2 CreatedAtUtc
        datetime2 EndedAtUtc
        varchar EndedBy
        varchar Kind
        datetime2 ReadAtUtc "null"
        nvarchar Reason
        datetime2 StartedAtUtc
        uniqueidentifier SupportSessionId
        uniqueidentifier TenantId FK
    }
    TenantPlacement {
        uniqueidentifier TenantId PK,FK
        datetime2 CreatedAtUtc
        uniqueidentifier CreatedBy "null"
        varchar DatabaseKey
        varchar Region
        rowversion RowVersion
        varchar State
        varchar Tier
        datetime2 UpdatedAtUtc
        uniqueidentifier UpdatedBy "null"
    }
    ProductDay {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier StoreId PK,FK
        date BusinessDate PK
        uniqueidentifier MenuItemId PK
        uniqueidentifier SoldAsId PK
        char Currency PK
        bigint DiscountMinor
        bigint GrossMinor
        int Quantity
        bigint RefundMinor
        int RefundedQuantity
    }
    SalesDay {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier StoreId PK,FK
        date BusinessDate PK
        varchar Source PK
        varchar Type PK
        char Currency PK
        bigint DiscountMinor
        bigint FeeMinor
        bigint FeeRefundMinor
        bigint GrossMinor
        int Orders
        bigint RefundMinor
        int Refunds
        bigint TaxMinor
        bigint TaxRefundMinor
        bigint TipMinor
        bigint TipRefundMinor
    }
    SalesHour {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier StoreId PK,FK
        date BusinessDate PK
        int LocalHour PK
        char Currency PK
        bigint DiscountMinor
        bigint FeeMinor
        bigint FeeRefundMinor
        bigint GrossMinor
        int Orders
        bigint RefundMinor
        int Refunds
        bigint TaxMinor
        bigint TaxRefundMinor
        bigint TipMinor
        bigint TipRefundMinor
    }
    SummaryProgress {
        int Id PK
        datetime2 RefreshedAtUtc
        binary Watermark
    }
    TaxDay {
        uniqueidentifier TenantId PK,FK
        uniqueidentifier StoreId PK,FK
        date BusinessDate PK
        varchar Code PK
        decimal Rate PK
        char Currency PK
        nvarchar Name
        bigint TaxMinor
        bigint TaxRefundMinor
        bigint TaxableMinor
        bigint TaxableRefundMinor
    }
    Category ||--o{ CategoryItem : "TenantId, CategoryId"
    Customer |o--o{ Order : "TenantId, CustomerId"
    Device |o--o{ Order : "TenantId, DeviceId"
    Membership ||--o{ Invite : "TenantId, MembershipId"
    Membership ||--o{ MembershipStore : "TenantId, MembershipId"
    Membership |o--o{ Order : "TenantId, CreatedByMembershipId"
    Membership |o--o{ OrderDiscount : "TenantId, MembershipId"
    Membership |o--o{ StoreSoldOut : "TenantId, SetByMembershipId"
    Membership ||--o{ UserSession : "TenantId, MembershipId"
    Menu ||--o{ Category : "TenantId, MenuId"
    Menu ||--o{ Order : "TenantId, MenuId"
    MenuImage |o--o{ MenuItem : "TenantId, ImageId"
    MenuItem ||--o{ CategoryItem : "TenantId, MenuItemId"
    MenuItem |o--o{ MenuItem : "TenantId, MealUpgradeComboId"
    MenuItem ||--o{ MenuItemModifierGroup : "TenantId, MenuItemId"
    MenuItem |o--o{ ModifierOption : "TenantId, LinkedMenuItemId"
    MenuItem |o--o{ OrderLine : "TenantId, MenuItemId"
    MenuItem ||--o{ StoreMenuItem : "TenantId, MenuItemId"
    MenuItem |o--o{ StoreSoldOut : "TenantId, MenuItemId"
    ModifierGroup ||--o{ MenuItemModifierGroup : "TenantId, ModifierGroupId"
    ModifierGroup ||--o{ ModifierOption : "TenantId, ModifierGroupId"
    ModifierOption ||--o{ OrderLineOption : "TenantId, ModifierOptionId"
    ModifierOption ||--o{ StoreModifierOption : "TenantId, ModifierOptionId"
    ModifierOption |o--o{ StoreSoldOut : "TenantId, ModifierOptionId"
    Order ||--o{ DeliveryJob : "TenantId, OrderId"
    Order ||--o{ OrderDiscount : "TenantId, OrderId"
    Order ||--o{ OrderLine : "TenantId, OrderId"
    Order ||--o{ OrderStatusChange : "TenantId, OrderId"
    Order ||--o{ OrderTax : "TenantId, OrderId"
    Order ||--o{ Payment : "TenantId, OrderId"
    Order ||--o{ Refund : "TenantId, OrderId"
    OrderLine |o--o{ OrderLine : "TenantId, OrderId, ParentLineId"
    OrderLine ||--o{ OrderLineOption : "TenantId, OrderLineId"
    OrderLine ||--o{ OrderLineTax : "TenantId, OrderId, OrderLineId"
    OrderLine ||--o{ RefundLine : "TenantId, OrderId, OrderLineId"
    OrderTax ||--o{ OrderLineTax : "TenantId, OrderId, OrderTaxId"
    OrderTax ||--o{ RefundLineTax : "TenantId, OrderId, OrderTaxId"
    Payment ||--o{ Refund : "TenantId, OrderId, PaymentId"
    Plan ||--o{ Tenant : "PlanKey"
    PlatformUser ||--o{ PlatformUserPasskey : "UserId"
    PlatformUser ||--o{ PlatformUserToken : "UserId"
    PlatformUser ||--o{ SupportSession : "PlatformUserId"
    PromoCode |o--o{ OrderDiscount : "TenantId, PromoCodeId"
    Refund ||--o{ RefundLine : "TenantId, OrderId, RefundId"
    RefundLine ||--o{ RefundLineTax : "TenantId, RefundId, OrderLineId"
    Role ||--o{ Membership : "TenantId, RoleId"
    Role ||--o{ RolePermission : "TenantId, RoleId"
    Store ||--o{ Device : "TenantId, StoreId"
    Store ||--o{ MembershipStore : "TenantId, StoreId"
    Store ||--o{ Order : "TenantId, StoreId"
    Store ||--o{ ProductDay : "TenantId, StoreId"
    Store ||--o{ SalesDay : "TenantId, StoreId"
    Store ||--o{ SalesHour : "TenantId, StoreId"
    Store ||--o{ StoreMenuItem : "TenantId, StoreId"
    Store ||--o{ StoreModifierOption : "TenantId, StoreId"
    Store ||--o{ StoreOpeningPeriod : "TenantId, StoreId"
    Store ||--o| StoreOrderingSettings : "TenantId, StoreId"
    Store ||--o| StorePaymentSettings : "TenantId, StoreId"
    Store ||--o{ StoreSoldOut : "TenantId, StoreId"
    Store ||--o{ StoreTable : "TenantId, StoreId"
    Store ||--o{ TaxDay : "TenantId, StoreId"
    Store ||--o| TaxProfile : "TenantId, StoreId"
    TaxCategory ||--o{ MenuItem : "TenantId, TaxCategoryId"
    TaxCategory |o--o{ ModifierOption : "TenantId, TaxCategoryId"
    TaxProfile ||--o{ TaxComponent : "TenantId, StoreId"
    Tenant ||--o{ Category : "TenantId"
    Tenant ||--o{ CategoryItem : "TenantId"
    Tenant ||--o{ Customer : "TenantId"
    Tenant ||--o{ DeliveryJob : "TenantId"
    Tenant |o--o| DemoSlot : "TenantId"
    Tenant ||--o{ Device : "TenantId"
    Tenant ||--o{ IdempotencyKey : "TenantId"
    Tenant ||--o{ Invite : "TenantId"
    Tenant ||--o{ Membership : "TenantId"
    Tenant ||--o{ MembershipStore : "TenantId"
    Tenant ||--o{ Menu : "TenantId"
    Tenant ||--o{ MenuImage : "TenantId"
    Tenant ||--o{ MenuItem : "TenantId"
    Tenant ||--o{ MenuItemModifierGroup : "TenantId"
    Tenant ||--o{ ModifierGroup : "TenantId"
    Tenant ||--o{ ModifierOption : "TenantId"
    Tenant ||--o{ Order : "TenantId"
    Tenant ||--o{ OrderDiscount : "TenantId"
    Tenant ||--o{ OrderLine : "TenantId"
    Tenant ||--o{ OrderLineOption : "TenantId"
    Tenant ||--o{ OrderLineTax : "TenantId"
    Tenant ||--o{ OrderStatusChange : "TenantId"
    Tenant ||--o{ OrderTax : "TenantId"
    Tenant ||--o{ OutgoingEmail : "TenantId"
    Tenant ||--o{ PasswordReset : "TenantId"
    Tenant ||--o{ Payment : "TenantId"
    Tenant ||--o{ ProductDay : "TenantId"
    Tenant ||--o{ PromoCode : "TenantId"
    Tenant ||--o{ Refund : "TenantId"
    Tenant ||--o{ RefundLine : "TenantId"
    Tenant ||--o{ RefundLineTax : "TenantId"
    Tenant ||--o{ Role : "TenantId"
    Tenant ||--o{ RolePermission : "TenantId"
    Tenant ||--o{ SalesDay : "TenantId"
    Tenant ||--o{ SalesHour : "TenantId"
    Tenant ||--o{ Store : "TenantId"
    Tenant ||--o{ StoreMenuItem : "TenantId"
    Tenant ||--o{ StoreModifierOption : "TenantId"
    Tenant ||--o{ StoreOpeningPeriod : "TenantId"
    Tenant ||--o{ StoreOrderingSettings : "TenantId"
    Tenant ||--o{ StorePaymentSettings : "TenantId"
    Tenant ||--o{ StoreSoldOut : "TenantId"
    Tenant ||--o{ StoreTable : "TenantId"
    Tenant ||--o{ SupportSession : "TenantId"
    Tenant ||--o{ TaxCategory : "TenantId"
    Tenant ||--o{ TaxComponent : "TenantId"
    Tenant ||--o{ TaxDay : "TenantId"
    Tenant ||--o{ TaxProfile : "TenantId"
    Tenant ||--o{ TenantHost : "TenantId"
    Tenant ||--o{ TenantNotice : "TenantId"
    Tenant ||--o| TenantPlacement : "TenantId"
    Tenant ||--o| TenantSettings : "TenantId"
    Tenant ||--o{ UserSession : "TenantId"
    User |o--o{ Membership : "UserId"
    User ||--o{ PasswordReset : "UserId"
    User ||--o{ UserClaim : "UserId"
    User ||--o{ UserLogin : "UserId"
    User ||--o{ UserPasskey : "UserId"
    User ||--o{ UserToken : "UserId"
    class Category,CategoryItem,Customer,DeliveryJob,Device,Invite,Membership,MembershipStore,Menu,MenuImage,MenuItem,MenuItemModifierGroup,ModifierGroup,ModifierOption,Order,OrderDiscount,OrderLine,OrderLineOption,OrderLineTax,OrderStatusChange,OrderTax,Payment,PromoCode,Refund,RefundLine,RefundLineTax,Role,RolePermission,Store,StoreMenuItem,StoreModifierOption,StoreOpeningPeriod,StoreOrderingSettings,StorePaymentSettings,StoreSoldOut,StoreTable,TaxCategory,TaxComponent,TaxProfile,TenantSettings app
    class AuditLog audit
    class User,UserClaim,UserLogin,UserPasskey,UserToken identity
    class IdempotencyKey,JobRun,OutboxMessage,OutgoingEmail,PasswordReset,ProcessedWebhook,UserSession ops
    class DemoSlot,PaymentAccount,Plan,PlatformUser,PlatformUserPasskey,PlatformUserToken,SupportSession,Tenant,TenantHost,TenantNotice,TenantPlacement platform
    class ProductDay,SalesDay,SalesHour,SummaryProgress,TaxDay rpt
```

<!-- erd:end -->

## As built at M1

- **Designed but not built yet:** the tenant's payment columns, for a payment method configuration and a connected account. `PaymentAccount` came with M4, and a tenant finds its account by its market. A `Kind` on `TenantHost` was dropped (D25.4).
- **Built differently from the first board draft:** an invite points at the membership it fills in (`Invite.MembershipId`), so its role and stores live on that membership rather than on the invite and an `InviteStore` table. That membership has no account until the invite is accepted, which is why `Membership.UserId` is nullable. A demo persona is a membership with a `DemoPersonaKey` as well as an account flagged `IsDemoPersona`. Passkeys are Identity's own `UserPasskey` table (schema version 3).
- Platform staff have their own accounts in `platform.PlatformUser`, apart from restaurant staff. `AuditLog` has no foreign keys.
- `platform.SupportSession` (M2) records platform staff entering a tenant. It has a `TenantId` and is under row-level security, so a tenant sees only its own, but platform staff write it. The tenant login may change only its one-time handoff code and `LastSeenAtUtc` (M2-B2).
- `platform.TenantNotice` (M2-B3) tells the restaurant a support session ended: who, why, when, how, and whether it could make changes. It is written with the session's end (platform and jobs logins) and is under row-level security; the tenant login reads its own and may change only `ReadAtUtc`. It has no key to the session, so it outlives a deleted demo admin's sessions; the changes come from the audit log by `SupportSessionId`.
