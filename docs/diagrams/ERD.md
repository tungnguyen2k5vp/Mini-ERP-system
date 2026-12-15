# Entity relationships

~~~mermaid
erDiagram
    MES_PRODUCTION_ORDERS {
        int Id PK
        uniqueidentifier RequestId UK
        uniqueidentifier CreatedBy FK
        uniqueidentifier ProductId FK
        byte Status
        rowversion Version
    }
    MES_SERIALS {
        uniqueidentifier Id PK
        int OrderId FK
        varchar Code UK
        byte Stage
        int Sequence
        rowversion Version
    }
    MES_EVENTS {
        uniqueidentifier Id PK
        uniqueidentifier SerialId FK
        int OrderId FK
        uniqueidentifier ActorId FK
        byte Stage
        int Attempt
        int Sequence
        datetimeoffset OccurredAtUtc
        datetimeoffset RecordedAtUtc
    }
    PRODUCTS ||--o{ MES_PRODUCTION_ORDERS : manufactured_as
    USERS ||--o{ MES_PRODUCTION_ORDERS : creates
    MES_PRODUCTION_ORDERS ||--|{ MES_SERIALS : reserves
    MES_SERIALS ||--o{ MES_EVENTS : records
    USERS ||--o{ MES_EVENTS : submits
    PAYMENT_REVERSALS {
        bigint Id PK
        bigint PaymentId FK,UK
        uniqueidentifier RequestId UK
        datetime2 PostedAtUtc
        string Reason "max 300"
        uniqueidentifier UserId "nullable"
    }
    ORDERS {
        int Id PK
        byte Status "1-8; includes rejected and returned for revision"
        date ExpectedDate "nullable"
        varchar CreatePayloadHash "nullable SHA-256"
        int SourceQuotationId FK,UK "nullable"
        rowversion Version
    }
    DOCUMENTS {
        int Id PK
        varchar CreatePayloadHash "nullable SHA-256"
        bit IsEdited
        rowversion Version
    }
    AUDIT_LOGS {
        bigint Id PK
        uniqueidentifier UserId "nullable historical actor"
        string Entity
        string EntityId
        string Action
        datetime2 TimestampUtc
        string Reason "nullable; max 300"
        string InputVersion "nullable; base64 rowversion"
    }
    DOCUMENT_LINES {
        int DocumentId PK,FK
        uniqueidentifier ProductId PK,FK
        decimal Quantity
        decimal UnitCost
        decimal PostedSalesCost "nullable attributed sales cost"
    }
    PRODUCT_UNITS {
        uniqueidentifier ProductId PK,FK
        uniqueidentifier UnitId PK,FK
        decimal Factor
        rowversion Version
    }
    PRODUCT_BARCODES {
        varchar Code PK "ASCII case-sensitive"
        uniqueidentifier ProductId FK
        uniqueidentifier UnitId FK
        uniqueidentifier BaseUnitId FK
        decimal UnitFactor "frozen"
        rowversion Version
    }
    POLICIES {
        uniqueidentifier WarehouseId PK,FK
        uniqueidentifier ProductId PK,FK
        decimal Maximum
        rowversion Version
    }
    LOTS {
        uniqueidentifier Id PK
        uniqueidentifier ProductId FK
        string Code "unique per product"
        date ExpiryDate "nullable"
    }
    TURNS {
        uniqueidentifier Id PK
        uniqueidentifier ConversationId FK
        uniqueidentifier RequestId "unique per conversation"
        decimal ReservedCostUsd
        string RequiredGrantsJson
    }
    USERS ||--o{ USER_ROLES : assigned
    ROLES ||--o{ USER_ROLES : grants
    ROLES ||--o{ ROLE_CLAIMS : contains
    USERS ||--o{ REFRESH_SESSIONS : owns
    USERS |o..o{ AUDIT_LOGS : attributed_to
    LOOKUPS ||--o{ PRODUCTS : category_or_unit
    PRODUCTS ||--o{ PRODUCT_UNITS : defines
    LOOKUPS ||--o{ PRODUCT_UNITS : alternate_unit
    PRODUCTS ||--o{ PRODUCT_BARCODES : identifies
    LOOKUPS ||--o{ PRODUCT_BARCODES : base_or_selected_unit
    LOOKUPS ||--o{ BALANCES : warehouse
    PRODUCTS ||--o{ BALANCES : held_as
    LOOKUPS ||--o{ POLICIES : warehouse
    PRODUCTS ||--o{ POLICIES : plans
    POLICIES ||--o{ PLANNING_BATCH_ITEMS : checked_against
    PLANNING_BATCHES ||--o{ PLANNING_BATCH_ORDERS : creates
    ORDERS ||--o| PLANNING_BATCH_ORDERS : generated_as
    PLANNING_BATCH_ORDERS ||--|{ PLANNING_BATCH_ITEMS : records
    PRODUCTS ||--o| LOT_TRACKING : tracks
    LOT_TRACKING ||--o{ LOTS : defines
    LOTS ||--o{ LOT_BALANCES : held_as
    BALANCES ||--o{ LOT_BALANCES : splits
    LOT_BALANCES ||--o{ LOT_MOVEMENTS : changes
    LOOKUPS ||--o{ DOCUMENTS : origin_or_destination
    DOCUMENTS ||--|{ DOCUMENT_LINES : specifies
    PRODUCTS ||--o{ DOCUMENT_LINES : recorded_item
    DOCUMENT_LINES ||--o{ STOCK_LOT_ALLOCATIONS : plans
    DOCUMENT_LINES ||--o{ LOT_MOVEMENTS : posts
    DOCUMENTS ||--o{ MOVEMENTS : posts
    PRODUCTS ||--o{ MOVEMENTS : moved_item
    LOOKUPS ||--o{ MOVEMENTS : moved_at
    DOCUMENTS |o--o| DOCUMENTS : reverses
    BUSINESS_PARTNERS ||--o{ ORDERS : trades
    BUSINESS_PARTNERS ||--o{ QUOTATIONS : requested_by
    QUOTATIONS ||--|{ QUOTATION_LINES : snapshots
    PRODUCTS ||--o{ QUOTATION_LINES : quoted
    QUOTATIONS |o--o| ORDERS : converts_to
    BUSINESS_PARTNERS |o--o{ PRICE_LISTS : customer_scope
    CUSTOMER_GROUPS |o--o{ PRICE_LISTS : group_scope
    CUSTOMER_GROUPS ||--o{ CUSTOMER_GROUP_MEMBERS : contains
    BUSINESS_PARTNERS ||--o{ CUSTOMER_GROUP_MEMBERS : joins
    PRICE_LISTS ||--|{ PRICE_TIERS : offers
    PRODUCTS ||--o{ PRICE_TIERS : priced
    ORDERS ||--|{ ORDER_LINES : contains
    PRODUCTS ||--o{ ORDER_LINES : snapshots
    ORDERS ||--o{ FULFILLMENTS : permits
    DOCUMENTS ||--o| FULFILLMENTS : posts
    DOCUMENTS ||--o| INVOICES : generates
    ORDERS ||--o{ INVOICES : originates
    INVOICES ||--o{ ALLOCATIONS : settles
    PAYMENTS ||--|{ ALLOCATIONS : distributes
    PAYMENTS ||--o| PAYMENT_REVERSALS : corrected_by
    BUSINESS_PARTNERS ||--o{ PAYMENTS : pays_or_receives
    USERS ||--o{ CONVERSATIONS : owns
    CONVERSATIONS ||--o{ TURNS : contains
~~~

Audit attribution retains the user identifier in the historical record. SQL Server does not enforce a cascading dependency from audit entries.

Successful audit events supply maker attribution and document history through Entity/EntityId, with an Entity/EntityId/Id index. No historical creator is inferred when attribution is absent. Create hashes identify original input across edits; old draft contents are not retained for restoration.

The diagram focuses on business links. Lookup kinds form part of the applicable composite foreign keys. Quotation and order lines retain commercial snapshots. Lot balances and lot movements supplement aggregate stock and costing. Assistant records carry a separate owner-bound lifecycle under migration 13. [Database design](../DATABASE_DESIGN.md)

Migration 14 adds production orders, globally unique serial codes and append-only station events under the `mes` schema. The event foreign key `(SerialId, OrderId)` references `Serials(Id, OrderId)`. Unique indexes on `(SerialId, Sequence)` and `(SerialId, Stage, Attempt)` preserve the order and numbering of attempts. Production orders retain the product SKU, name and unit name captured at creation. [MES API and data rules](../MES_API.md)
