# C1 Data model (ERD)

Every table in the EF Core model, with its columns, keys and links. The diagram between the markers is generated from the model: [`ErdTests`](../../apps/api/tests/Demo.UnitTests/Data/ErdTests.cs) fails the build when it differs, so it always matches the code. After a model change, run the unit tests with `UPDATE_ERD=1` and commit this file.

**Decisions:** D9.1, D6.2, D6.4, D7.1, D7.5, D8.1, D8.2, D25.4, D10.1, D9.3, D10.5
**Key:** blue = `platform` schema · green = `identity` · yellow = `app` (tenant-owned) · red = `audit` · grey = `ops` · `"null"` = nullable column · links are named by their foreign-key columns

Rules the diagram doesn't draw (D9.1): every table with a `TenantId` sits under row-level security, links between tenant-owned tables include `TenantId`, and their indexes lead with it. Keys are sequential GUIDs assigned in the app. Types are the SQL Server types without their lengths, and `UK` marks single-column unique keys only, so lengths and composite unique keys aren't checked here; the migrations hold them.

<!-- erd:start (generated from the EF model by ErdTests; do not edit) -->

```mermaid
erDiagram
    classDef app fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef audit fill:#F5B7B1,stroke:#C0817B,color:#5B1F1A
    classDef identity fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef ops fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    classDef platform fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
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
    Category ||--o{ CategoryItem : "TenantId, CategoryId"
    Membership ||--o{ Invite : "TenantId, MembershipId"
    Membership ||--o{ MembershipStore : "TenantId, MembershipId"
    Membership |o--o{ StoreSoldOut : "TenantId, SetByMembershipId"
    Membership ||--o{ UserSession : "TenantId, MembershipId"
    Menu ||--o{ Category : "TenantId, MenuId"
    MenuImage |o--o{ MenuItem : "TenantId, ImageId"
    MenuItem ||--o{ CategoryItem : "TenantId, MenuItemId"
    MenuItem ||--o{ MenuItemModifierGroup : "TenantId, MenuItemId"
    MenuItem ||--o{ StoreMenuItem : "TenantId, MenuItemId"
    MenuItem |o--o{ StoreSoldOut : "TenantId, MenuItemId"
    ModifierGroup ||--o{ MenuItemModifierGroup : "TenantId, ModifierGroupId"
    ModifierGroup ||--o{ ModifierOption : "TenantId, ModifierGroupId"
    ModifierOption ||--o{ StoreModifierOption : "TenantId, ModifierOptionId"
    ModifierOption |o--o{ StoreSoldOut : "TenantId, ModifierOptionId"
    Plan ||--o{ Tenant : "PlanKey"
    PlatformUser ||--o{ PlatformUserPasskey : "UserId"
    PlatformUser ||--o{ PlatformUserToken : "UserId"
    PlatformUser ||--o{ SupportSession : "PlatformUserId"
    Role ||--o{ Membership : "TenantId, RoleId"
    Role ||--o{ RolePermission : "TenantId, RoleId"
    Store ||--o{ Device : "TenantId, StoreId"
    Store ||--o{ MembershipStore : "TenantId, StoreId"
    Store ||--o{ StoreMenuItem : "TenantId, StoreId"
    Store ||--o{ StoreModifierOption : "TenantId, StoreId"
    Store ||--o{ StoreOpeningPeriod : "TenantId, StoreId"
    Store ||--o| StoreOrderingSettings : "TenantId, StoreId"
    Store ||--o| StorePaymentSettings : "TenantId, StoreId"
    Store ||--o{ StoreSoldOut : "TenantId, StoreId"
    Store ||--o| TaxProfile : "TenantId, StoreId"
    TaxCategory ||--o{ MenuItem : "TenantId, TaxCategoryId"
    TaxCategory |o--o{ ModifierOption : "TenantId, TaxCategoryId"
    TaxProfile ||--o{ TaxComponent : "TenantId, StoreId"
    Tenant ||--o{ Category : "TenantId"
    Tenant ||--o{ CategoryItem : "TenantId"
    Tenant ||--o{ Device : "TenantId"
    Tenant ||--o{ Invite : "TenantId"
    Tenant ||--o{ Membership : "TenantId"
    Tenant ||--o{ MembershipStore : "TenantId"
    Tenant ||--o{ Menu : "TenantId"
    Tenant ||--o{ MenuImage : "TenantId"
    Tenant ||--o{ MenuItem : "TenantId"
    Tenant ||--o{ MenuItemModifierGroup : "TenantId"
    Tenant ||--o{ ModifierGroup : "TenantId"
    Tenant ||--o{ ModifierOption : "TenantId"
    Tenant ||--o{ OutgoingEmail : "TenantId"
    Tenant ||--o{ PasswordReset : "TenantId"
    Tenant ||--o{ Role : "TenantId"
    Tenant ||--o{ RolePermission : "TenantId"
    Tenant ||--o{ Store : "TenantId"
    Tenant ||--o{ StoreMenuItem : "TenantId"
    Tenant ||--o{ StoreModifierOption : "TenantId"
    Tenant ||--o{ StoreOpeningPeriod : "TenantId"
    Tenant ||--o{ StoreOrderingSettings : "TenantId"
    Tenant ||--o{ StorePaymentSettings : "TenantId"
    Tenant ||--o{ StoreSoldOut : "TenantId"
    Tenant ||--o{ SupportSession : "TenantId"
    Tenant ||--o{ TaxCategory : "TenantId"
    Tenant ||--o{ TaxComponent : "TenantId"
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
    class Category,CategoryItem,Device,Invite,Membership,MembershipStore,Menu,MenuImage,MenuItem,MenuItemModifierGroup,ModifierGroup,ModifierOption,Role,RolePermission,Store,StoreMenuItem,StoreModifierOption,StoreOpeningPeriod,StoreOrderingSettings,StorePaymentSettings,StoreSoldOut,TaxCategory,TaxComponent,TaxProfile,TenantSettings app
    class AuditLog audit
    class User,UserClaim,UserLogin,UserPasskey,UserToken identity
    class JobRun,OutboxMessage,OutgoingEmail,PasswordReset,ProcessedWebhook,UserSession ops
    class PaymentAccount,Plan,PlatformUser,PlatformUserPasskey,PlatformUserToken,SupportSession,Tenant,TenantHost,TenantNotice,TenantPlacement platform
```

<!-- erd:end -->

## As built at M1

- **Designed but not built yet:** `PaymentAccount` and the tenant's payment columns (M4). A `Kind` on `TenantHost` was dropped (D25.4).
- **Built differently from the first board draft:** an invite points at the membership it fills in (`Invite.MembershipId`), so its role and stores live on that membership rather than on the invite and an `InviteStore` table. That membership has no account until the invite is accepted, which is why `Membership.UserId` is nullable. A demo persona is a membership with a `DemoPersonaKey` as well as an account flagged `IsDemoPersona`. Passkeys are Identity's own `UserPasskey` table (schema version 3).
- Platform staff have their own accounts in `platform.PlatformUser`, apart from restaurant staff. `AuditLog` has no foreign keys.
- `platform.SupportSession` (M2) records platform staff entering a tenant. It has a `TenantId` and is under row-level security, so a tenant sees only its own, but platform staff write it. The tenant login may change only its one-time handoff code and `LastSeenAtUtc` (M2-B2).
- `platform.TenantNotice` (M2-B3) tells the restaurant a support session ended: who, why, when, how, and whether it could make changes. It is written with the session's end (platform and jobs logins) and is under row-level security; the tenant login reads its own and may change only `ReadAtUtc`. It has no key to the session, so it outlives a deleted demo admin's sessions; the changes come from the audit log by `SupportSessionId`.
