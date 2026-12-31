# Product Catalog Business and Functional Specification

**Feature ID:** CAT-001  
**Status:** Approved  
**Module:** Product Catalog  
**Authority:** This specification records the approved catalog decisions supplied for CAT-001 and identifies other business rules that require explicit approval. It does not authorize technical planning, implementation, migrations, or database operations.

## 1. Objective

Define the business purpose, user-visible behavior, approved rules, and unresolved decisions for a Product Catalog serving different types of retail businesses. The catalog must describe sellable products and their variants without assuming that every retailer sells clothing or uses Size and Color.

The first business use case is a clothing store. The catalog must also accommodate other retail goods, including products described by business-specific specifications, and simple products that have no variant-defining attributes.

## 2. Business Context

Retail staff need a consistent way to identify products, organize the assortment, distinguish configurations that are sold separately, and maintain each variant's current selling price. Product information must be usable by future modules such as POS and inventory without making the catalog responsible for sales, purchasing, or stock operations.

The ERP currently targets a single branch and uses EGP as its default currency. Initially, each customer has an independent application installation and database. Multi-Tenant architecture is not in this feature's scope. The catalog's business concepts must remain useful across retail business types; clothing-specific attributes are examples, not mandatory fields or permanent catalog assumptions.

The existing project requirements describe a clothing-store use case. CAT-001 establishes the broader approved retail scope for this feature only; it does not modify or supersede unrelated project requirements or existing specifications.

## 3. Scope and Out of Scope

### 3.1 In scope

- Create, view, and edit products and their independently sellable variants.
- Activate and deactivate products and variants.
- Organize products through categories that support parent/child hierarchy. Each Product belongs to exactly one Category.
- Optionally associate zero or one Brand with a Product. A Brand may be associated with multiple Products.
- Maintain the fixed optional Size and Color Variant fields; no customer-defined attributes or dynamic attribute fields are in scope.
- Generate a unique SKU for every variant strictly by the system; SKU is read-only / non-editable in all product and variant screens (see amendment note in Section 18).
- Optionally add or edit one base barcode for a variant, plus optional unique barcodes per unit of measure (`ProductVariantUnit`) — globally unique across BOTH tables — see [uom-amendment.md](uom-amendment.md).
- Maintain one current base selling price per variant (kept strictly in sync with its base `ProductVariantUnit` selling price), plus optional per-unit selling prices via `ProductVariantUnit` — see [uom-amendment.md](uom-amendment.md).
- Optionally upload a local Product Image and/or per-Variant Image (variants without an image automatically fall back to the Product Image).
- Optionally store a reference `DefaultPurchasePrice` per variant strictly to pre-fill new purchase invoice lines (does NOT participate in MWAC inventory costing, valuation, or accounting).
- Search and filter catalog records with server-side pagination, barcode search across both variant and unit barcodes, and read-only stock/MWAC cost display in product maintenance views.
- Preserve catalog identity and avoid catalog changes rewriting completed sales data in future modules.

### 3.2 Out of scope

- Inventory quantities, availability calculations, stock movements, stock adjustments, or stock alerts.
- Purchase invoices, suppliers, purchase prices, or inventory valuation/cost calculations.
- POS transactions, discounts, tax/VAT, payments, returns, exchanges, or historical transaction-price storage.
- Serial-number tracking or individually identifiable physical-item tracking. This may be considered only through a separately approved feature.
- Multi-branch operation or Multi-Tenant implementation. A future Multi-Tenant option may be evaluated separately; it must not be introduced here.
- A fixed clothing-only attribute model or an assumption that all products require Size, Color, or any other particular attribute.
- Technical design, persistence schema, migrations, implementation tasks, or permission policy. These require later review and approval under the feature workflow.

## 4. Actors and Business Users

- **Shop owner / business decision-maker:** Defines the assortment, category structure, brands, attributes, and catalog policies; reviews important business decisions that are not yet approved.
- **Catalog maintainer:** Creates and updates products, variants, identifiers, and selling prices as part of daily operations. In the initial release, catalog management is restricted to Admin users.
- **Product lookup user:** Searches the catalog to identify products and variants. Future POS, inventory, and purchasing users are consumers of catalog information, not owners of those workflows in CAT-001.
- **Future business modules:** Consume stable product and variant identities and catalog data through approved interfaces. They must not treat a mutable current catalog price as the price of an already completed transaction.

Only Admin users manage the Product Catalog in the initial release. No catalog-change approval workflow is required. Normal application and system error logging remains in effect.

## 5. Business Concepts and Definitions

- **Product:** The general item maintained in the retailer's assortment, such as a Basic T-Shirt, Washing Machine, or Belt. A Product has a required Name (unique together with Category and Brand, case-insensitive after trimming), an optional Description, exactly one required Category, and zero or one optional Brand. A Product groups one or more Variants.
- **Product Variant (Variant):** An independently sellable configuration belonging to one Product. A Variant has a required unique SKU, a required current selling price, an optional Barcode, and optional fixed Size and Color fields. Each Product must have at least one Variant.
- **Size:** An optional fixed Variant field used to distinguish sellable configurations. It is not required for every Variant.
- **Color:** An optional fixed Variant field used to distinguish sellable configurations. It is not required for every Variant.
- **SKU:** The catalog's unique stock-keeping identifier assigned to a Variant. The system automatically generates a SKU in the format `SKU-{GUID}` for each new Variant when no SKU is manually supplied, and users may manually enter or edit it. SKU uniqueness is catalog-wide and applies to active and inactive Variants.
- **Barcode:** An optional identifier associated with a Variant. A Variant may have zero or one Barcode, and each assigned Barcode is globally unique across all Variants in the customer's catalog. A Barcode may be replaced or removed.
- **Current selling price:** The one required current selling price maintained for a Variant. It must be zero or greater and supports two decimal places. It is not a purchase price, inventory valuation, or historical transaction price.
- **Category:** A product classification with a required Name and an optional parent/child relationship with other categories. Category Names are unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`). Categories cannot be moved/reparented after creation.
- **Brand:** Optional brand information associated with a Product, with a required Name. A Product has zero or one Brand, and a Brand may be associated with multiple Products. Brand Names are unique across all Brands.
- **Active / inactive:** Independent catalog availability statuses for Products and Variants. Deactivating a Product does not deactivate its Variants, and deactivating a Variant does not deactivate its parent Product.

## 6. Functional Requirements

### FR-1: Product creation and maintenance

- An Admin user must be able to create, view, and edit a Product.
- The Product Name is required. Duplicate `(Name, Category, Brand)` combinations are prohibited (case-insensitive after trimming leading and trailing whitespace); the same Name is permitted when Category or Brand differs. During Excel import, rows matching an existing `(Name, Category, Brand)` are added as new Variants to that existing Product.
- Description is optional.
- Exactly one Category is required for every Product; a Product cannot be assigned to multiple Categories.
- Brand is optional. A Product may have zero or one Brand, and a Brand may be associated with multiple Products. Brand rename and deactivation lifecycle questions remain governed by unresolved OBD-5. Hard deletion of Brands is prohibited.
- Creating a Product includes creating its initial Variant in the same business operation. A Product must not be persisted as a standalone catalog record without at least one Variant.
- The initial release uses only the fixed Product fields above. Model, Manufacturer, Country of Origin, Material, Warranty Period, and other customer-defined Product fields are not in scope.
- Product-level lifecycle details remain subject to their applicable Open Business Decisions.

### FR-2: Variant creation and maintenance

- An Admin user must be able to create, view, and edit Variants belonging to a Product.
- Each Variant has a required unique SKU and exactly one required current selling price.
- Barcode is optional and a Variant may have zero or one Barcode. A Barcode must be unique across all Variants in the customer's catalog and may be replaced or removed.
- Size and Color are optional fixed Variant fields. A Variant may have Size only, Color only, both, or neither.
- Different Variants may have identical Size/Color combinations. These combinations are not unique; the Variant's unique SKU distinguishes it.
- Every Product must have at least one Variant. Removing or deactivating a Variant must not leave the Product without a Variant; the precise removal/deactivation policy is subject to the lifecycle decisions below.

### FR-3: Product and Variant activation

- An Admin user must be able to activate and deactivate Products and Variants.
- Product and Variant statuses are independent.
- Deactivating a Product does not automatically deactivate its Variants.
- Deactivating a Variant does not deactivate its parent Product.
- An active Product may have all its Variants inactive.
- Status must be visible to users performing product maintenance and lookup.
- Status changes must not rewrite or remove completed sales information maintained by a future sales module.
- In future sales workflows, both the Product and the selected Variant must be active for the item to be eligible for sale.

### FR-4: Catalog lookup

- Users must be able to search Products and Variants using relevant fixed catalog information, including Product Name, SKU, Barcode when present, Category, Brand when present, Size and Color when present, and active status.
- Results must make the Product-to-Variant relationship clear, including the Variant's Size and Color fields, SKU, current selling price, and status.
- Because each assigned Barcode is globally unique across Variants, Barcode lookup must not silently return an arbitrary matching Variant. Barcode format, normalization, case-sensitivity, and reuse details remain deferred.
- Search results include active records by default.
- An `Include Inactive` option includes inactive records.
- Product Name, Description, Size, and Color use partial matching.
- SKU and Barcode use exact matching.
- Category and Brand are searched or filtered by the selected Category or Brand.
- Sorting and pagination behavior remain technical details and must not invent additional business policy.

## 7. Business Rules

### 7.1 Approved decisions

1. A product may have multiple variants. Creating a product includes creating its initial variant in the same business creation flow; a product must not be persisted as a standalone catalog record without at least one variant.
2. A Product Name is required. The combination `(Name, Category, Brand)` must be unique (case-insensitive after trimming leading and trailing whitespace); reusing the same Name under a different Category or Brand is allowed. During Excel import, rows matching an existing `(Name, Category, Brand)` are added as Variants on that Product.
3. Product Description is optional. The initial release has no customer-defined or dynamic Product fields.
4. Every Product belongs to exactly one required Category. A Category has a required Name; Category Names must be unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`). Comparison is case-insensitive after trimming leading and trailing whitespace. Categories cannot be moved/reparented after creation. A Category may contain multiple Products, and a Product cannot belong to multiple Categories.
5. Brand is optional. A Product may have zero or one Brand, and a Brand may be associated with multiple Products. A Brand has a required Name; Brand Names must be unique across all Brands. Comparison is case-insensitive after trimming leading and trailing whitespace. Brand lifecycle decisions remain subject to OBD-5.
6. Every Variant has a required unique SKU and exactly one required current selling price. The system generates a SKU for every new Variant, but users may manually enter or edit it.
7. Barcode is optional; a Variant may have zero or one Barcode. Every assigned Barcode is globally unique across all Variants in the customer's catalog. A Barcode may be replaced or removed. Barcode format, normalization, case-sensitivity, and reuse remain deferred.
8. Size and Color are optional fixed Variant fields. A Variant may have Size only, Color only, both, or neither.
9. Identical Size/Color combinations are allowed across different Variants. No uniqueness constraint applies to the combination; the Variant's unique SKU distinguishes it.
10. Customers cannot add custom fields or define dynamic attributes in the initial release. No Attribute Management UI or dynamic attribute-definition/value tables are in scope.
11. Additional fields may be introduced later through normal product development.
12. The catalog is for a general-purpose retail ERP. Clothing is the first use case, not a requirement that every Product use Size or Color.
13. Each customer initially has an independent application installation and database. Multi-Tenant architecture is not in scope now.
14. Inventory quantities and movements, purchase prices and invoices, POS sales, historical transaction prices, inventory valuation, and serial-number tracking implementation are not owned by CAT-001.
15. Each Variant must have exactly one current Selling Price. The Selling Price must be zero or greater and supports two decimal places. Negative Selling Prices are not allowed.
16. Product and Variant statuses are independent. Deactivating one does not automatically deactivate the other. An active Product may have all inactive Variants.
17. In future sales workflows, both the Product and the selected Variant must be active for sale eligibility.
18. Hard deletion is not allowed for Products, Variants, Categories, or Brands; deactivation preserves records and relationships for future references and historical data.
19. In the initial release, only Admin users manage the Product Catalog. No approval workflow is required for catalog changes.
20. Default search results include active records. `Include Inactive` includes inactive records. Partial matching applies to Product Name, Description, Size, and Color; exact matching applies to SKU and Barcode; Category and Brand use selected-value filtering.

### 7.2 Catalog integrity and future records

- Editing a current catalog price must not change the price already recorded for a completed sale in a future sales module.
- Product or variant maintenance must not rewrite completed sales records. Future transaction specifications must define how they preserve the sold item identity and transaction-time values.
- Catalog identifiers and references must be treated as business data consumed by future modules. Hard deletion is prohibited for Products, Variants, Categories, and Brands; records and relationships are preserved through deactivation for future references and historical data. SKU reuse remains prohibited under OBD-6.
- The catalog must not create or alter inventory quantities. A new or edited variant does not itself imply stock on hand.

## 8. Product and Variant Lifecycle

The business lifecycle supported by this specification is:

1. **Create Product:** The catalog user enters a required unique Product Name, optional Description, exactly one required Category, and zero or one optional Brand, then creates the initial Variant in the same business operation. A Product must not be persisted as a standalone catalog record without at least one Variant. No draft-Product lifecycle is defined.
2. **Create Variant:** The user supplies exactly one current selling price, a required SKU, optional Barcode, and optional fixed Size and Color fields as part of Variant creation. The system generates a SKU; the user may accept or replace it with a manually entered SKU. Different Variants may have identical Size/Color combinations; their unique SKUs distinguish them. No draft-Variant lifecycle is defined.
3. **Maintain:** The user may edit the fixed approved Product and Variant fields and identifiers, subject to validation and the rule that completed future sales data is not rewritten. Multiple Variants with identical Size/Color combinations remain permitted, provided each has its own unique SKU.
4. **Activate/deactivate:** Admin users may change independent Product and Variant statuses. Deactivating a Product or Variant does not deactivate the other. An active Product may have all inactive Variants. Future sale eligibility requires both the Product and selected Variant to be active.
5. **Retain records:** Use deactivation instead of hard deletion. Preserve Products, Variants, Categories, Brands, relationships, and existing SKU non-reuse rules.
6. **Historical reference:** Future transaction workflows must preserve what was sold and the transaction-time selling price independently of later catalog edits. CAT-001 does not prescribe a storage design or transaction workflow.

Hard deletion is not allowed for Products, Variants, Categories, or Brands. Use deactivation instead and preserve records and relationships for future references and historical data. Existing SKU non-reuse rules remain unchanged.

## 9. Categories and Brands Management

### 9.1 Categories

- Users must be able to create, view, and edit categories and establish parent/child relationships.
- Every Category has a required Name that must not be null, empty, or whitespace-only.
- Category Names are unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`).
- Category Name comparison is case-insensitive after trimming leading and trailing whitespace. Internal whitespace handling remains unspecified.
- Every Product belongs to exactly one Category.
- A Category may contain multiple Products.
- A Product cannot be assigned to multiple Categories.
- Maximum hierarchy depth and deactivation lifecycle rules remain Open Business Decisions. Moving/reparenting a category after creation is not supported; each category remains under its assigned parent. Hard deletion is not allowed.
- A category change must not alter historical sales data.

### 9.2 Brands

- Brand association is optional; Products without a Brand must be supported.
- Every Brand has a required Name that must not be null, empty, or whitespace-only.
- Brand Names are unique across all Brands.
- Brand Name comparison is case-insensitive after trimming leading and trailing whitespace. Internal whitespace handling remains unspecified.
- A Product may have zero or one Brand.
- A Brand may be associated with multiple Products.
- A Product cannot have multiple Brands.
- Users must be able to maintain brand information and use it to identify or filter products.
- Behavior when a Brand is renamed or deactivated remains an Open Business Decision. Hard deletion is not allowed.

## 10. Attribute Management

- The initial release does not implement customer-defined attributes or Attribute Management.
- Customers cannot add custom fields or define dynamic attribute definitions or values.
- No Attribute Management UI, dynamic attribute-definition tables, or dynamic attribute-value tables are in scope.
- Size and Color are fixed optional Variant fields, not universal requirements.
- A Variant may have Size only, Color only, both, or neither.
- Identical Size/Color combinations are allowed across different Variants. These combinations are not unique; each Variant's SKU distinguishes it.
- Additional fields may be introduced later through normal product development.

## 11. SKU and Barcode Rules

### 11.1 SKU

- The system automatically generates a SKU in the format `SKU-{GUID}` for every new Variant when no SKU is manually supplied.
- Users may manually enter or edit a SKU.
- SKU uniqueness is enforced across all Variants within the customer's catalog installation.
- SKU comparison is case-insensitive. For example, `ABC-123` and `abc-123` are considered the same SKU.
- Leading and trailing whitespace is trimmed before SKU comparison. Internal whitespace handling remains unspecified.
- Generated and manually entered SKUs follow the same uniqueness and comparison rules.
- Deactivating a Variant does not release or permit reuse of its SKU.
- A SKU must not be reused after a Variant is deactivated. Hard deletion is not allowed.
- A SKU collision must be reported as a validation error and must not silently overwrite, merge, or assign the existing Variant's SKU to another Variant.
- The approved automatic generation format is `SKU-{GUID}`. No SKU sequence or additional prefix configuration is defined.

### 11.2 Barcode

- A Barcode is optional and may be added after a Variant is created.
- A Variant may have zero or one base Barcode; additional unit-specific Barcodes are supported via `ProductVariantUnit` (see [uom-amendment.md](uom-amendment.md)). Each assigned Barcode is globally unique.
- Every assigned Barcode must be globally unique across all Variants in the customer's catalog.
- A user may replace or remove a Variant's Barcode.
- Barcode format, normalization, case-sensitivity, and reuse rules are not defined and remain explicitly deferred for later business or technical decisions.

## 12. Selling Price Rules

- Every Variant has one required current base Selling Price in the catalog, and may define additional per-unit Selling Prices via `ProductVariantUnit` (see [uom-amendment.md](uom-amendment.md)).
- Variants belonging to the same Product may have different current Selling Prices.
- A Selling Price must be zero or greater; negative Selling Prices are not allowed.
- A Selling Price supports two decimal places.
- Additional rounding or precision rules are not defined by this specification and remain deferred unless separately approved.
- The current Selling Price is not the supplier purchase price, inventory valuation, or accounting cost.
- EGP is the system's default business currency. This feature does not introduce another currency or a per-Variant currency choice.
- Updating the current Selling Price affects catalog information for future use only; it must not revise a completed transaction's recorded price in a future sales module. Tax/VAT calculation itself is outside CAT-001.

## 13. Validation Rules

The catalog must validate, at minimum:

- A Product Name must be provided; the combination `(Name, Category, Brand)` must be unique (case-insensitive after trimming).
- Description is optional.
- Exactly one Category must be provided for every Product; a Product must not be assigned to multiple Categories.
- Every Category has a required Name that must not be null, empty, or whitespace-only. Category Names must be unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`). Category Name comparison is case-insensitive after trimming leading and trailing whitespace; internal whitespace handling remains unspecified.
- A Brand is optional for a Product. A Product may have no more than one Brand, and a Brand may be associated with multiple Products.
- Every Brand has a required Name that must not be null, empty, or whitespace-only. Brand Names must be unique across all Brands. Brand Name comparison is case-insensitive after trimming leading and trailing whitespace; internal whitespace handling remains unspecified. Category and Brand have separate uniqueness scopes, so one may use the same Name as the other.
- Brand lifecycle validation remains governed by unresolved OBD-5.
- A Product must not be persisted as a standalone catalog record without at least one associated Variant; Product creation includes its initial Variant in the same business operation.
- A Variant belongs to one Product, has one catalog-wide unique SKU, and exactly one current selling price provided when the Variant is created.
- The system generates a SKU for every new Variant; manually entered and edited SKUs receive the same uniqueness and comparison rules.
- SKU comparison is case-insensitive and trims leading and trailing whitespace. Internal whitespace handling remains unspecified.
- A SKU cannot duplicate another Variant's SKU across the customer's catalog installation, including a deactivated Variant.
- Generated and manually entered SKUs must not be reused after deactivation. Hard deletion is not permitted.
- Identical Size/Color combinations are allowed for different Variants. The catalog must not impose a uniqueness constraint on those fixed fields.
- Size and Color are both optional; neither is universal for every Variant.
- A Variant may have zero or one base Barcode; additional unit-specific Barcodes are supported via `ProductVariantUnit` (see [uom-amendment.md](uom-amendment.md)). Each assigned Barcode is globally unique.
- A Barcode must be globally unique across all Variants in the customer's catalog.
- A Variant's Barcode may be replaced or removed.
- Barcode format, normalization, case-sensitivity, and reuse rules remain deferred and must not be invented in validation or technical planning.
- Every Variant must have exactly one current Selling Price that is zero or greater and supports two decimal places.
- Negative Selling Prices are not allowed. Additional rounding or precision rules remain deferred.
- Product and Variant status changes must preserve independent statuses and the Product's minimum-one-Variant rule. Future sale eligibility requires both statuses to be active.
- Hard deletion is not allowed for Products, Variants, Categories, or Brands; deactivation and record retention are required.
- Catalog changes require no approval workflow in the initial release.
- Input must be validated on the server. Invalid data must be reported to the user as a clear validation error and must not be accepted as a successful catalog change.

The following validation policy must not be invented in the technical plan: dynamic attribute types/ranges/units or dynamic attribute storage; Barcode format, normalization, case-sensitivity, and reuse; additional Selling Price rounding or precision rules beyond two decimal places; category hierarchy constraints; Brand rename/deactivation lifecycle policy; and lifecycle transition policy. Resolve the associated Open Business Decisions first. Product identity uniqueness is resolved: the combination `(Name, Category, Brand)` is unique (trimmed, case-insensitive). Category and Brand Name uniqueness are resolved within their separate scopes as specified above. Internal whitespace normalization for Category or Brand Names is not approved. Size/Color combination uniqueness is not unresolved: identical combinations are allowed.

## 14. Search and Filtering Requirements

Users must be able to find products and variants using:

- Product Name using partial matching.
- Description using partial matching.
- SKU using exact matching.
- Barcode using exact matching when one is assigned.
- Category using the selected Category.
- Brand using the selected Brand.
- Fixed Variant Size and Color values using partial matching.
- Product and Variant active/inactive status.

Search results include active records by default. The `Include Inactive` option includes inactive records. Search results must distinguish multiple Variants of one Product and provide their SKU, fixed Size and Color values when present, current selling price, and status. Search must not require Size or Color for every Product or expose inventory quantities as catalog-owned data.

## 15. Future Integration Boundaries

- **POS / Sales:** May use product and variant identity, sellable configuration, identifiers, and current selling price as catalog inputs. The future sales feature must define and preserve transaction-time prices and sold-item details; a catalog price edit must not change completed sales. A catalog item is eligible for sale only when both the Product and selected Variant are active.
- **Inventory:** May associate quantities and Stock Movements with Product Variants, consistent with the existing project domain guidance. CAT-001 does not create stock, calculate availability, or change quantities.
- **Purchasing:** May reference variants and suppliers and record purchase costs in its own approved workflow. Catalog selling prices are not purchase prices.
- **Reporting / Accounting:** May consume catalog identities and transaction records. Inventory valuation and accounting cost calculations are outside this feature.
- **Serial tracking:** Individually identifiable units may be relevant to appliances or other goods; no serial tracking behavior is approved here.
- **Retail business variation:** Additional fixed fields may be introduced later through normal product development. The initial release does not support customer-defined attributes and must not make Size or Color universally required.
- **Installation and tenancy:** The initial independent-installation/database model remains. No tenant identity, tenant isolation mechanism, shared-database tenancy, or tenant-aware catalog behavior is introduced by this feature.

## 16. Open Business Decisions

The following questions are unresolved and must be answered by the Product Owner/business stakeholders before affected behavior is implemented. No option below is approved by inclusion in this specification.

### OBD-1: Required descriptive product information

**Approved decision:** A Product Name is required. The combination `(Name, Category, Brand)` must be unique (case-insensitive after trimming), while reusing the same Name under a different Category or Brand is permitted. On Excel import, rows matching an existing `(Name, Category, Brand)` are added as new Variants on that existing Product. Description is optional. The initial release does not support customer-defined descriptive fields; its fixed Product fields are Name, Description, exactly one Category, and zero or one optional Brand.

Every Product must also have at least one Variant. Product creation includes its initial variant in the same business creation flow, and a product must not be persisted as a standalone catalog record. This applies even when the product has no variant-defining attributes. No separate draft-product lifecycle is defined by this specification.

**Scenario:** Staff create or edit a Product and may legitimately reuse a generic Name (e.g. Basic T-Shirt) across different Categories or Brands, while preventing duplicate Products with identical `(Name, Category, Brand)`.  
**Implications:** Composite uniqueness prevents accidental duplicates and reporting splits without forcing artificial suffixes into Product Names, and allows Excel import to cleanly extend matching Products with new Variants. Customer-defined descriptive fields are excluded from the initial release.  
**Status:** Approved.

### OBD-2: Simplified fixed Product and Variant fields

**Approved decision:** The initial release uses a small fixed set of fields. Dynamic, customer-defined attributes are excluded.

The fixed Product fields are:
- Name: required.
- Description: optional.
- Category: required; exactly one Category per Product.
- Brand: optional; zero or one Brand per Product, and a Brand may be associated with multiple Products. Brand lifecycle remains subject to unresolved OBD-5.

The fixed Variant fields are:
- SKU: required and unique across the catalog.
- Selling Price: required; exactly one current selling price per Variant.
- Barcode: optional; zero or one per Variant.
- Size: optional.
- Color: optional.

The fixed Category and Brand fields are:
- Category Name: required; unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`).
- Brand Name: required; unique across all Brands.
- Category and Brand Name comparison is case-insensitive after trimming leading and trailing whitespace.
- Category and Brand have separate uniqueness scopes.

Model, Manufacturer, Country of Origin, Material, Warranty Period, and customer-defined fields are not in the initial release. No Attribute Management UI, dynamic attribute-definition tables, or dynamic attribute-value tables will be implemented.

**Implications:** This fixed model is simple to maintain and avoids customer configuration in the initial release. Additional fields may be introduced later through normal product development.
**Status:** Approved and resolved for the initial release.

### OBD-3: Attribute value representation and validation

**Approved decision:** Dynamic attribute value types, validation, and storage are out of the initial release scope because dynamic attributes are excluded. Size and Color are fixed optional Variant fields and must not introduce a dynamic attribute framework.

Identical Size/Color combinations remain allowed across different Variants. The Variant's unique SKU remains the identifier distinguishing those Variants.

**Implications:** The initial release requires no dynamic value-type configuration or storage. Future dynamic attributes or validation rules are deferred and may be considered through normal product development.
**Status:** Resolved for the initial delivery scope; dynamic attributes remain deferred.

### OBD-4: Product-to-category cardinality and category lifecycle

**Approved decision:** Categories support Parent/Child hierarchy. Every Product belongs to exactly one Category, and a Category may contain multiple Products. A Product cannot belong to multiple Categories.

Every Category has a required Name that must not be null, empty, or whitespace-only. Category Names are unique within the same Parent Category among non-deleted categories (`(ParentCategoryId, NormalizedName)`). Category Name comparison is case-insensitive after trimming leading and trailing whitespace; internal whitespace handling remains unspecified.

Maximum hierarchy depth and category deactivation lifecycle behavior remain open and must not be invented in the initial implementation. Moving/reparenting a category after creation is not supported; each category remains under its assigned parent. Hard deletion is not allowed.

**Status:** Resolved for Category cardinality and Category Name requirements/uniqueness. Remaining hierarchy and lifecycle policy questions remain Open Business Decisions.

### OBD-5: Product-to-brand cardinality and brand lifecycle

**Approved decision:** Brand is optional for a Product. A Product may have zero or one Brand, and a Brand may be associated with multiple Products. A Product cannot have multiple Brands.

Every Brand has a required Name that must not be null, empty, or whitespace-only. Brand Names are unique across all Brands. Brand Name comparison is case-insensitive after trimming leading and trailing whitespace; internal whitespace handling remains unspecified. Category and Brand have separate uniqueness scopes.

Lifecycle behavior when a Brand is renamed or deactivated remains open and must not be invented. Hard deletion of Brands is prohibited; Brands are retained and deactivated instead.

**Implications:** This cardinality keeps Brand association simple while allowing common reuse across Products. Brand rename/deactivation lifecycle rules are not yet approved and must remain outside implementation assumptions.
**Status:** Resolved for Brand cardinality and Brand Name requirements/uniqueness. Remaining Brand lifecycle policy remains Open Business Decisions.

### OBD-6: SKU generation, comparison, uniqueness, and reuse

**Approved decision:** The system automatically generates a SKU for every new Variant. Users may manually enter or edit a SKU, and generated and manually entered SKUs follow the same rules.

SKU uniqueness is enforced across all Variants within the customer's catalog installation. SKU comparison is case-insensitive, so `ABC-123` and `abc-123` are the same SKU. Leading and trailing whitespace is trimmed before comparison. Internal whitespace handling remains unspecified.

Deactivating a Variant does not release or permit reuse of its SKU. A SKU must not be reused. Hard deletion is not allowed.

The automatic SKU generation format is `SKU-{GUID}`. Users may still enter or edit SKUs manually. Generated and manually entered SKUs use the same comparison and uniqueness rules. No SKU sequence or additional prefix configuration is approved.

**Implications:** The approved rules provide stable, catalog-wide Variant identification and prevent ambiguous reuse, while leaving implementation details for later planning.
**Status:** Approved and resolved for SKU generation, comparison, uniqueness, deactivation, and reuse.

### OBD-7: Barcode cardinality, uniqueness, and maintenance

**Approved decision:** A Barcode is optional, and each Variant may have zero or one Barcode. A Barcode must be globally unique across all Variants in the customer's catalog. The user may replace or remove a Variant's Barcode.

Barcode format, normalization, case-sensitivity, and reuse rules are not defined and remain explicitly deferred for later business or technical decisions.

**Implications:** Global uniqueness prevents two Variants from sharing an assigned Barcode. Replacement and removal allow corrections, while deferred format and reuse details must not be assumed during implementation.
**Status:** Approved and resolved for cardinality, global uniqueness, replacement, and removal. Format, normalization, case-sensitivity, and reuse remain deferred.

### OBD-8: Selling Price bounds and numeric policy

**Approved decision:** Each Variant must have exactly one current Selling Price. The Selling Price must be zero or greater, so zero is allowed and negative values are not allowed. A Selling Price supports two decimal places.

Additional rounding or precision rules beyond two decimal places remain deferred and must not be invented.

**Implications:** Zero supports no-charge or zero-priced items, while negative values are prohibited. Two decimal places establish the approved catalog precision; any rounding behavior beyond that requirement remains open.
**Status:** Approved and resolved for required price, non-negative bounds, and two-decimal-place support. Additional rounding or precision rules remain deferred.

### OBD-9: Product and Variant activation

**Approved decision:** Product and Variant statuses are independent. Deactivating a Product does not automatically deactivate its Variants, and deactivating a Variant does not deactivate its parent Product. An active Product may have all its Variants inactive. In future sales workflows, both the Product and selected Variant must be active for the item to be eligible for sale.

**Implications:** Reactivation and future workflow visibility do not introduce additional status rules beyond these approved relationships.
**Status:** Approved and resolved.

### OBD-10: Deletion and data retention

**Approved decision:** Hard deletion is not allowed for Products, Variants, Categories, or Brands. Use deactivation instead of deletion. Preserve records and relationships to protect future references and historical data. Existing SKU non-reuse rules remain unchanged.

**Status:** Approved and resolved.

### OBD-11: Catalog roles and approvals

**Approved decision:** In the initial release, only Admin users manage the Product Catalog. No approval workflow is required for catalog changes. This decision does not remove normal application or system error logging.

**Status:** Approved and resolved.

### OBD-12: Search defaults and matching

**Approved decision:** Search results include active records by default. An `Include Inactive` option includes inactive records. Product Name, Description, Size, and Color use partial matching. SKU and Barcode use exact matching. Category and Brand are searched or filtered by the selected Category or Brand.

**Status:** Approved and resolved.

## 17. Acceptance Criteria

The CAT-001 specification is ready for review when:

- It defines a general-purpose retail Product Catalog and clearly treats Size and Color as optional fixed Variant fields rather than universal requirements.
- It captures all approved decisions for Products and Variants, including a required Product Name unique together with Category and Brand (with Excel variant-merge when all three match), optional Description, exactly one required Category, zero or one optional Brand, required nonblank Category/Brand Names, separate per-parent Category and catalog-wide Brand Name uniqueness, the fixed optional Size and Color Variant fields, independent activation statuses, and the active-both sale-eligibility rule.
- It captures the minimum-one-Variant requirement with initial Variant creation in the same business flow and no standalone persisted Product, exactly one required current Selling Price per Variant that is zero or greater with two decimal places, automatically generated and manually editable catalog-wide unique SKUs, case-insensitive SKU comparison after trimming leading and trailing whitespace, non-reuse after deactivation, zero-or-one optional globally unique Barcode per Variant that may be replaced or removed, category hierarchy, independent customer installations, and the absence of Multi-Tenant implementation.
- It defines the expected fixed-field Product, Variant, Category, Brand, identifier, price, activation, lookup, and validation behaviors without inventing unresolved policy or dynamic attributes.
- It does not impose uniqueness on Product Names or identical Size/Color combinations. It preserves inactive and historical records through deactivation and does not allow hard deletion.
- It distinguishes catalog current price from purchase cost, inventory valuation, and future transaction-time historical prices.
- It states the boundaries to inventory, purchasing, POS/sales, accounting, and serial tracking.
- It lists each important unresolved business decision with its scenario, options, implications, and explicit Open Business Decision status.
- It does not create or imply approval of an implementation plan, tasks, technical architecture change, source code, tests, migration, or database action.

The following acceptance details remain blocked on the relevant Open Business Decisions: remaining category hierarchy depth/deactivation details; Brand rename/deactivation lifecycle details; Barcode format, normalization, case-sensitivity, and reuse; and additional Selling Price rounding or precision rules.

## 18. Product Enhancements Amendment (2026-12-30)

The following approved enhancements supersede earlier conflicting clauses above while preserving historical integrity and existing module boundaries:

1. **System-Generated Read-Only SKU (All Screens):**
   - SKUs are generated automatically by the system on Product creation and Variant creation (6-character uppercase alphanumeric alphabet excluding ambiguous chars, uniqueness enforced catalog-wide).
   - Manual SKU entry and editing are **disabled across all UI screens** (`CreateProduct`, `AddVariant`, `EditVariant`). Any tampered SKU posted on create/add/edit is ignored by the web controller in favor of system generation or the existing SKU.

2. **Product & Variant Images (Local Server Storage):**
   - `Product.ImagePath` (optional, max 500 chars) stores the main product image.
   - `ProductVariant.ImagePath` (optional, max 500 chars) stores an optional variant-specific image.
   - **Fallback Rule:** When displaying a variant, the effective image is `variant.ImagePath ?? product.ImagePath`.
   - Images are stored locally on the server under `wwwroot/uploads/catalog/` using server-generated GUID filenames. Allowed formats: `.jpg`, `.jpeg`, `.png`, `.webp` (verified by extension, MIME type, and magic bytes). Replacing or removing an image deletes the previous file only after the database update succeeds.

3. **Reference Default Purchase Price (`DefaultPurchasePrice`):**
   - `ProductVariant.DefaultPurchasePrice` (`decimal(18,2)?`, nullable, `>= 0` when set, max 2 decimal places) is an **optional reference value only**.
   - It is used solely to pre-fill the unit purchase price when creating/editing purchase invoice lines (scaled by the selected unit's conversion factor) and may be freely overridden on the invoice.
   - It **never** participates in Moving Weighted Average Cost (MWAC), inventory valuation, COGS, or accounting journal entries.

4. **Unified Barcode Uniqueness & Search:**
   - Barcodes on `ProductVariant` and `ProductVariantUnit` are trimmed before validation, persistence, and lookup.
   - Global barcode uniqueness is enforced **across BOTH `ProductVariants.Barcode` and `ProductVariantUnits.Barcode`** on all create and update operations.
   - Catalog search by Barcode matches both `ProductVariant.Barcode` and any assigned `ProductVariantUnit.Barcode` on that variant.

5. **Bidirectional Base Unit Selling Price Sync & Unit Editing:**
   - Existing `ProductVariantUnit` records can be edited (selling price, barcode, default sales/purchase flags; conversion factor remains locked when used in transactions or when `IsBaseUnit == true`).
   - Every variant must retain its base unit (`IsBaseUnit == true`, `ConversionFactor == 1`). The base unit cannot be deleted, deactivated, or unmarked as base.
   - Updating `ProductVariant.SellingPrice` automatically updates the base `ProductVariantUnit.SellingPrice`, and updating the base `ProductVariantUnit.SellingPrice` automatically updates `ProductVariant.SellingPrice`, preventing price drift with POS/Sales.

6. **Server-Side Pagination & Read-Only Inventory Summary:**
   - `Catalog/Index` uses server-side pagination (`PageNumber`, `PageSize`, default 20, max 100) via the shared `_Pagination` component while KPI summary cards reflect the full filtered result set.
   - Product list and details views display **read-only** Stock On Hand and Moving Weighted Average Cost (MWAC) aggregated from `StockBalances` (plus Estimated Margin and a direct link to `Inventory/Product`) without modifying catalog ownership of inventory operations.

7. **UX Helpers & Barcode Label Printing:**
   - `CreateProduct` provides a client-side **Size × Color Matrix Generator** to generate variant cards in bulk using Variant #1's price and base unit.
   - Variant and `VariantUnits` barcode inputs provide an optional one-click internal EAN-13 barcode generator (prefix `200`, valid check digit).
   - `Catalog/Index` variants drawer includes a direct shortcut to `VariantUnits`.
   - `Catalog/PrintLabels` renders offline printable barcode labels (EAN-13 / Code 128B SVG) for a product's variants and their assigned units with configurable copies, label size presets, and display toggles.
