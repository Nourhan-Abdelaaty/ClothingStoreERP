using System.Globalization;
using System.Resources;

namespace ClothingStoreERP.Web.Resources;

public sealed class SharedResource
{
    private static readonly ResourceManager ResourceManager = new(
        "ClothingStoreERP.Web.Resources.SharedResource",
        typeof(SharedResource).Assembly);

    public static string Language_Arabic => GetString(nameof(Language_Arabic));
    public static string Language_English => GetString(nameof(Language_English));
    public static string Navigation_Home => GetString(nameof(Navigation_Home));
    public static string Navigation_MainGroup => GetString(nameof(Navigation_MainGroup));
    public static string Navigation_Login => GetString(nameof(Navigation_Login));
    public static string Navigation_Logout => GetString(nameof(Navigation_Logout));
    public static string Navigation_Privacy => GetString(nameof(Navigation_Privacy));
    public static string Layout_MainNavigation => GetString(nameof(Layout_MainNavigation));
    public static string Layout_ToggleNavigation => GetString(nameof(Layout_ToggleNavigation));
    public static string Layout_Footer => GetString(nameof(Layout_Footer));
    public static string Layout_SkipToContent => GetString(nameof(Layout_SkipToContent));
    public static string Layout_CloseNavigation => GetString(nameof(Layout_CloseNavigation));
    public static string Layout_CollapseSidebar => GetString(nameof(Layout_CollapseSidebar));
    public static string Layout_ExpandSidebar => GetString(nameof(Layout_ExpandSidebar));
    public static string Sidebar_SearchLabel => GetString(nameof(Sidebar_SearchLabel));
    public static string Sidebar_SearchPlaceholder => GetString(nameof(Sidebar_SearchPlaceholder));
    public static string Sidebar_SearchClear => GetString(nameof(Sidebar_SearchClear));
    public static string Sidebar_SearchNoResults => GetString(nameof(Sidebar_SearchNoResults));
    public static string Sidebar_SearchNoResultsHint => GetString(nameof(Sidebar_SearchNoResultsHint));
    public static string Sidebar_SearchResultsCount => GetString(nameof(Sidebar_SearchResultsCount));
    public static string Sidebar_Section_Operations => GetString(nameof(Sidebar_Section_Operations));
    public static string Sidebar_Section_Reports => GetString(nameof(Sidebar_Section_Reports));
    public static string Sidebar_Section_Setup => GetString(nameof(Sidebar_Section_Setup));
    public static string Sidebar_Section_MasterData => GetString(nameof(Sidebar_Section_MasterData));
    public static string Sidebar_Section_Transactions => GetString(nameof(Sidebar_Section_Transactions));
    public static string Sidebar_ExpandModule => GetString(nameof(Sidebar_ExpandModule));
    public static string Sidebar_CollapseModule => GetString(nameof(Sidebar_CollapseModule));
    public static string Sidebar_OpenSearch => GetString(nameof(Sidebar_OpenSearch));
    public static string Language_SwitchLabel => GetString(nameof(Language_SwitchLabel));

    public static string Login_Title => GetString(nameof(Login_Title));
    public static string Login_IdentifierLabel => GetString(nameof(Login_IdentifierLabel));
    public static string Login_PasswordLabel => GetString(nameof(Login_PasswordLabel));
    public static string Login_Submit => GetString(nameof(Login_Submit));
    public static string Login_GenericFailure => GetString(nameof(Login_GenericFailure));
    public static string Login_RequiredIdentifier => GetString(nameof(Login_RequiredIdentifier));
    public static string Login_RequiredPassword => GetString(nameof(Login_RequiredPassword));
    public static string Login_AdminPortal => GetString(nameof(Login_AdminPortal));
    public static string Login_WelcomeBack => GetString(nameof(Login_WelcomeBack));
    public static string Login_SupportingText => GetString(nameof(Login_SupportingText));
    public static string Login_SecurityNote => GetString(nameof(Login_SecurityNote));
    public static string Login_BrandKicker => GetString(nameof(Login_BrandKicker));
    public static string Login_BrandHeading => GetString(nameof(Login_BrandHeading));
    public static string Login_BrandText => GetString(nameof(Login_BrandText));
    public static string Login_BrandFooter => GetString(nameof(Login_BrandFooter));
    public static string Login_AdminPortalAccessibleName => GetString(nameof(Login_AdminPortalAccessibleName));
    public static string Password_Show => GetString(nameof(Password_Show));
    public static string Password_Hide => GetString(nameof(Password_Hide));
    public static string Password_ShowAccessible => GetString(nameof(Password_ShowAccessible));
    public static string Password_HideAccessible => GetString(nameof(Password_HideAccessible));

    public static string Validation_Required => GetString(nameof(Validation_Required));
    public static string Validation_StringLength => GetString(nameof(Validation_StringLength));
    public static string Validation_ComparePasswords => GetString(nameof(Validation_ComparePasswords));

    public static string AccessDenied_Title => GetString(nameof(AccessDenied_Title));
    public static string AccessDenied_Message => GetString(nameof(AccessDenied_Message));
    public static string AccessDenied_ReturnHome => GetString(nameof(AccessDenied_ReturnHome));

    public static string InitialSetup_Title => GetString(nameof(InitialSetup_Title));
    public static string InitialSetup_UsernameLabel => GetString(nameof(InitialSetup_UsernameLabel));
    public static string InitialSetup_PasswordLabel => GetString(nameof(InitialSetup_PasswordLabel));
    public static string InitialSetup_ConfirmPasswordLabel => GetString(nameof(InitialSetup_ConfirmPasswordLabel));
    public static string InitialSetup_Submit => GetString(nameof(InitialSetup_Submit));
    public static string InitialSetup_ExistingUsers => GetString(nameof(InitialSetup_ExistingUsers));
    public static string InitialSetup_StatusFailure => GetString(nameof(InitialSetup_StatusFailure));
    public static string InitialSetup_ProvisioningFailure => GetString(nameof(InitialSetup_ProvisioningFailure));
    public static string InitialSetup_Created => GetString(nameof(InitialSetup_Created));
    public static string InitialSetup_RequiredUsername => GetString(nameof(InitialSetup_RequiredUsername));
    public static string InitialSetup_RequiredPassword => GetString(nameof(InitialSetup_RequiredPassword));
    public static string InitialSetup_RequiredConfirmPassword => GetString(nameof(InitialSetup_RequiredConfirmPassword));
    public static string InitialSetup_StringLengthUsername => GetString(nameof(InitialSetup_StringLengthUsername));
    public static string InitialSetup_AdminPortalAccessibleName => GetString(nameof(InitialSetup_AdminPortalAccessibleName));
    public static string InitialSetup_BrandKicker => GetString(nameof(InitialSetup_BrandKicker));
    public static string InitialSetup_BrandText => GetString(nameof(InitialSetup_BrandText));

    public static string Error_GeneralTitle => GetString(nameof(Error_GeneralTitle));
    public static string Error_GeneralMessage => GetString(nameof(Error_GeneralMessage));
    public static string Error_RequestIdLabel => GetString(nameof(Error_RequestIdLabel));
    public static string Common_Cancel => GetString(nameof(Common_Cancel));
    public static string Common_Submit => GetString(nameof(Common_Submit));
    public static string Common_Return => GetString(nameof(Common_Return));
    public static string Home_Title => GetString(nameof(Home_Title));
    public static string Privacy_Title => GetString(nameof(Privacy_Title));
    public static string Privacy_Content => GetString(nameof(Privacy_Content));
    public static string Error_DevelopmentMode => GetString(nameof(Error_DevelopmentMode));
    public static string Error_DevelopmentInstructions => GetString(nameof(Error_DevelopmentInstructions));
    public static string Error_DevelopmentWarning => GetString(nameof(Error_DevelopmentWarning));

    public static string Catalog_NameRequired => GetString(nameof(Catalog_NameRequired));
    public static string Catalog_CategoryRequired => GetString(nameof(Catalog_CategoryRequired));
    public static string Catalog_SkuRequired => GetString(nameof(Catalog_SkuRequired));
    public static string Catalog_PriceRequired => GetString(nameof(Catalog_PriceRequired));
    public static string Catalog_BaseUnitRequired => GetString(nameof(Catalog_BaseUnitRequired));
    public static string Catalog_CategoryNameRequired => GetString(nameof(Catalog_CategoryNameRequired));
    public static string Catalog_BrandNameRequired => GetString(nameof(Catalog_BrandNameRequired));
    public static string Catalog_UnitNameRequired => GetString(nameof(Catalog_UnitNameRequired));
    public static string Catalog_MaxLength200 => GetString(nameof(Catalog_MaxLength200));
    public static string Catalog_MaxLength100 => GetString(nameof(Catalog_MaxLength100));
    public static string Catalog_MaxLength20 => GetString(nameof(Catalog_MaxLength20));
    public static string Catalog_PriceNonNegative => GetString(nameof(Catalog_PriceNonNegative));
    public static string Catalog_Sku => GetString(nameof(Catalog_Sku));

    public static string Inventory_Direction => GetString(nameof(Inventory_Direction));
    public static string Inventory_Quantity => GetString(nameof(Inventory_Quantity));
    public static string Inventory_UnitCost => GetString(nameof(Inventory_UnitCost));
    public static string Inventory_TotalValue => GetString(nameof(Inventory_TotalValue));
    public static string Inventory_AdjustmentCategory => GetString(nameof(Inventory_AdjustmentCategory));
    public static string Inventory_Reason => GetString(nameof(Inventory_Reason));
    public static string Inventory_Notes => GetString(nameof(Inventory_Notes));
    public static string Inventory_StocktakeScope => GetString(nameof(Inventory_StocktakeScope));
    public static string Inventory_SkuIdsLabel => GetString(nameof(Inventory_SkuIdsLabel));
    public static string Inventory_Error_VariantRequired => GetString(nameof(Inventory_Error_VariantRequired));
    public static string Inventory_Error_QuantityPositive => GetString(nameof(Inventory_Error_QuantityPositive));
    public static string Inventory_Error_QuantityScale => GetString(nameof(Inventory_Error_QuantityScale));
    public static string Inventory_Error_CostBasisRequired => GetString(nameof(Inventory_Error_CostBasisRequired));
    public static string Inventory_Error_InvalidUnitCost => GetString(nameof(Inventory_Error_InvalidUnitCost));
    public static string Inventory_Error_InvalidTotalValue => GetString(nameof(Inventory_Error_InvalidTotalValue));
    public static string Inventory_Error_TotalValueMustBePositive => GetString(nameof(Inventory_Error_TotalValueMustBePositive));
    public static string Inventory_Error_TotalValueMustBePositiveForSku => GetString(nameof(Inventory_Error_TotalValueMustBePositiveForSku));
    public static string Inventory_Error_InvalidAdjustmentCategory => GetString(nameof(Inventory_Error_InvalidAdjustmentCategory));
    public static string Inventory_Error_PhysicalQuantityNonNegative => GetString(nameof(Inventory_Error_PhysicalQuantityNonNegative));
    public static string Inventory_Error_ReasonRequired => GetString(nameof(Inventory_Error_ReasonRequired));
    public static string Inventory_Error_ReasonMaxLength => GetString(nameof(Inventory_Error_ReasonMaxLength));
    public static string Inventory_Error_NotesMaxLength => GetString(nameof(Inventory_Error_NotesMaxLength));
    public static string Inventory_Error_LineNotesMaxLength => GetString(nameof(Inventory_Error_LineNotesMaxLength));
    public static string Inventory_Error_AtLeastOneLine => GetString(nameof(Inventory_Error_AtLeastOneLine));
    public static string Inventory_Error_DuplicateVariantLine => GetString(nameof(Inventory_Error_DuplicateVariantLine));
    public static string Inventory_Error_SubsetSelectionRequired => GetString(nameof(Inventory_Error_SubsetSelectionRequired));

    public static string Inventory_Error_SameSourceAndDestinationWarehouse => GetString(nameof(Inventory_Error_SameSourceAndDestinationWarehouse));

    public static string Purchasing_Error_SupplierNameRequired => GetString(nameof(Purchasing_Error_SupplierNameRequired));
    public static string Purchasing_Error_SupplierNameMaxLength => GetString(nameof(Purchasing_Error_SupplierNameMaxLength));
    public static string Purchasing_Error_DuplicateSupplierName => GetString(nameof(Purchasing_Error_DuplicateSupplierName));
    public static string Purchasing_Error_SupplierRequired => GetString(nameof(Purchasing_Error_SupplierRequired));
    public static string Purchasing_Error_AtLeastOneLine => GetString(nameof(Purchasing_Error_AtLeastOneLine));
    public static string Purchasing_Error_VariantRequired => GetString(nameof(Purchasing_Error_VariantRequired));
    public static string Purchasing_Error_QuantityPositive => GetString(nameof(Purchasing_Error_QuantityPositive));
    public static string Purchasing_Error_PaymentAmountPositive => GetString(nameof(Purchasing_Error_PaymentAmountPositive));
    public static string Purchasing_Error_InitialPaidAmountNegative => GetString(nameof(Purchasing_Error_InitialPaidAmountNegative));
    public static string Purchasing_Error_PaymentMethodRequired => GetString(nameof(Purchasing_Error_PaymentMethodRequired));
    public static string Purchasing_Error_VoidReasonRequired => GetString(nameof(Purchasing_Error_VoidReasonRequired));
    public static string Purchasing_Error_ReturnReasonRequired => GetString(nameof(Purchasing_Error_ReturnReasonRequired));
    public static string Purchasing_Error_MaxLength50 => GetString(nameof(Purchasing_Error_MaxLength50));
    public static string Purchasing_Error_MaxLength100 => GetString(nameof(Purchasing_Error_MaxLength100));
    public static string Purchasing_Error_MaxLength254 => GetString(nameof(Purchasing_Error_MaxLength254));
    public static string Purchasing_Error_MaxLength500 => GetString(nameof(Purchasing_Error_MaxLength500));
    public static string Purchasing_Error_MaxLength1000 => GetString(nameof(Purchasing_Error_MaxLength1000));
    public static string Purchasing_Error_EmailInvalid => GetString(nameof(Purchasing_Error_EmailInvalid));
    public static string Purchasing_Error_InvoiceNotFound => GetString(nameof(Purchasing_Error_InvoiceNotFound));
    public static string Users_Error_ValidationRequired => GetString(nameof(Users_Error_ValidationRequired));
    public static string Users_Error_PasswordConfirmMismatch => GetString(nameof(Users_Error_PasswordConfirmMismatch));
    public static string Users_Error_RoleRequired => GetString(nameof(Users_Error_RoleRequired));
    public static string Accounting_Error_EntryDateRequired => GetString(nameof(Accounting_Error_EntryDateRequired));
    public static string Accounting_Error_DescriptionRequired => GetString(nameof(Accounting_Error_DescriptionRequired));
    public static string Accounting_Error_DescriptionMaxLength => GetString(nameof(Accounting_Error_DescriptionMaxLength));
    public static string Accounting_Error_NotesMaxLength => GetString(nameof(Accounting_Error_NotesMaxLength));
    public static string Accounting_Error_LineDescriptionMaxLength => GetString(nameof(Accounting_Error_LineDescriptionMaxLength));
    public static string Accounting_Error_ReversalReasonRequired => GetString(nameof(Accounting_Error_ReversalReasonRequired));
    public static string Accounting_Error_ReversalReasonMaxLength => GetString(nameof(Accounting_Error_ReversalReasonMaxLength));
    public static string Accounting_Error_ReversalDateRequired => GetString(nameof(Accounting_Error_ReversalDateRequired));

    public static string GetLocalizedString(string name, CultureInfo culture)
    {
        return ResourceManager.GetString(name, culture)
            ?? throw new InvalidOperationException($"Missing shared resource: {name}");
    }

    private static string GetString(string name)
    {
        return ResourceManager.GetString(name, CultureInfo.CurrentUICulture)
            ?? throw new InvalidOperationException($"Missing shared resource: {name}");
    }
}
