# Units of Measure (UoM) Specification Amendment

**Feature ID:** CAT-001-UOM  
**Status:** Approved & Implemented  
**Module:** Product Catalog (consumed by Sales, Purchasing, and Inventory)  
**Supersedes:** CAT-001 restrictions limiting a Variant to a single barcode and a single selling price.

## 1. Objective

Support general retail businesses (supermarkets, clothing stores, electrical appliance stores, etc.) that buy and sell the same product variant in multiple units of measure (e.g. Piece, Pack, Carton, Kilogram, Meter) **without** changing Inventory costing (MWAC) or stock balance math.

## 2. Core Design Rule (Base Unit Pattern)

- **Inventory stays strictly in base units.** `StockBalance`, `StockMovement`, MWAC `RemainingValue`, `COGS`, stocktakes, and opening balances are always recorded and calculated in the variant's base unit.
- Sales and purchasing transactions convert line quantities to base units (`BaseQuantity = Quantity * ConversionFactorSnapshot`) before posting stock movements.

## 3. Data Model

### 3.1 `UnitOfMeasure`
- `Id` (`Guid`, primary key)
- `Name` (`string`, max 100, unique case-insensitive via `NormalizedName`)
- `Symbol` (`string?`, max 20)
- `AllowFractions` (`bool`): controls whether decimal quantities (up to 3 decimal places, `decimal(18,3)`) are permitted.
- `IsActive` (`bool`)

### 3.2 `ProductVariantUnit`
Links a `ProductVariant` to one or more units of measure:
- `Id` (`Guid`, primary key)
- `ProductVariantId` (`Guid`, FK -> `ProductVariants`)
- `UnitOfMeasureId` (`Guid`, FK -> `UnitsOfMeasure`)
- `ConversionFactor` (`decimal(18,3)`, must be `> 0`; must equal `1` when `IsBaseUnit = true`)
- `SellingPrice` (`decimal(18,2)`, must be `>= 0`)
- `Barcode` (`string?`, max 200, globally unique when non-null)
- `IsBaseUnit` (`bool`): at most one per variant; cannot be deactivated.
- `IsDefaultSalesUnit` (`bool`)
- `IsDefaultPurchaseUnit` (`bool`)
- `IsActive` (`bool`)

### 3.3 Transaction Line Snapshots
`SalesInvoiceLine`, `PurchaseInvoiceLine`, `SalesReturnLine`, and `PurchaseReturnLine` store:
- `UnitOfMeasureId` (`Guid?`)
- `UnitNameSnapshot` (`string?`, max 100)
- `ConversionFactorSnapshot` (`decimal(18,3)`, default `1`)
- `BaseQuantity` (`decimal(18,3)`, `> 0`)
- `PurchaseInvoiceLine` also stores `BaseAcceptedQuantity` (`decimal(18,3)`, `>= 0`).

## 4. Key Business Rules

1. **Barcode lookup:** Sales/POS lookup searches `ProductVariantUnits.Barcode` first (returning the variant, matched unit, unit selling price, and conversion factor), then falls back to `ProductVariants.Barcode` or `Sku`.
2. **Conversion factor lock:** A unit's `ConversionFactor` cannot be changed once it has been referenced in any invoice or return line. Create a new unit mapping and deactivate the old one instead.
3. **Returns:** Sales and purchase returns always inherit `UnitOfMeasureId`, `UnitNameSnapshot`, and `ConversionFactorSnapshot` from the original invoice line so stock and MWAC cost reverse accurately.
4. **Fractional quantities:** When `AllowFractions` is `false`, fractional quantities are rejected. When `true`, up to 3 decimal places are supported.
5. **Base unit protection & price sync:** The base unit (`IsBaseUnit == true`, `ConversionFactor == 1`) cannot be deleted, deactivated, or unmarked as base. Existing unit mappings can be edited via the UI (`VariantUnits`). Updating `ProductVariant.SellingPrice` syncs the base unit's `SellingPrice`, and vice versa, so POS always reflects the latest selling price.
6. **Cross-table barcode uniqueness & search:** Variant and unit barcodes are trimmed and enforced globally unique across both `ProductVariants.Barcode` and `ProductVariantUnits.Barcode`. Catalog barcode search matches both tables.
5. **Backward compatibility:** Lines created without an explicit `UnitOfMeasureId` default to `ConversionFactorSnapshot = 1` and `BaseQuantity = Quantity`.
