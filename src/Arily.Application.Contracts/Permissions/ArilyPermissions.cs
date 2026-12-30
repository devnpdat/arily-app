namespace Arily.Permissions;

public static class ArilyPermissions
{
    public const string GroupName = "Arily";

    // CRM
    public static class Farmers
    {
        public const string Default = GroupName + ".Farmers";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class FarmerGardens
    {
        public const string Default = GroupName + ".FarmerGardens";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class Customers
    {
        public const string Default = GroupName + ".Customers";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    // Catalog
    public static class ProductCategories
    {
        public const string Default = GroupName + ".ProductCategories";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class UnitOfMeasures
    {
        public const string Default = GroupName + ".UnitOfMeasures";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class Products
    {
        public const string Default = GroupName + ".Products";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class ProductGrades
    {
        public const string Default = GroupName + ".ProductGrades";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    // Collection
    public static class CollectionSessions
    {
        public const string Default = GroupName + ".CollectionSessions";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class PurchaseOrders
    {
        public const string Default = GroupName + ".PurchaseOrders";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class WeighingTickets
    {
        public const string Default = GroupName + ".WeighingTickets";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
    }

    public static class Scales
    {
        public const string Default = GroupName + ".Scales";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class PurchaseAdvances
    {
        public const string Default = GroupName + ".PurchaseAdvances";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
    }

    // Inventory
    public static class Warehouses
    {
        public const string Default = GroupName + ".Warehouses";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class Lots
    {
        public const string Default = GroupName + ".Lots";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
        public const string Trace = Default + ".Trace";
        public const string LabTests = Default + ".LabTests";

        /// <summary>Xuất hồ sơ địa lý EUDR (GeoJSON) của lô (P3-03).</summary>
        public const string EudrExport = Default + ".EudrExport";

        /// <summary>Sửa nguồn gốc lô (P3-02).</summary>
        public const string EditOrigin = Default + ".EditOrigin";
    }

    // Finance
    public static class LossAdjustmentOrders
    {
        public const string Default = GroupName + ".LossAdjustmentOrders";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
    }

    public static class FarmerPayments
    {
        public const string Default = GroupName + ".FarmerPayments";
        public const string Create = Default + ".Create";
        public const string Delete = Default + ".Delete";
    }

    public static class FarmerBankAccounts
    {
        public const string Default = GroupName + ".FarmerBankAccounts";
        public const string Manage = Default + ".Manage";
    }

    public static class FarmerPaymentIntents
    {
        public const string Default = GroupName + ".FarmerPaymentIntents";
        public const string Create = Default + ".Create";
        public const string Confirm = Default + ".Confirm";
        public const string Cancel = Default + ".Cancel";
    }

    public static class ProductQualityRules
    {
        public const string Default = GroupName + ".ProductQualityRules";
        public const string Manage = Default + ".Manage";
    }

    // Sổ doanh thu hộ kinh doanh (P2-03)
    public static class BusinessLedger
    {
        public const string Default = GroupName + ".Finance.BusinessLedger";
        public const string ManageExpenses = Default + ".ManageExpenses";
    }

    public static class FarmerDebtLedgers
    {
        public const string Default = GroupName + ".FarmerDebtLedgers";
    }

    // Sales
    public static class SalesOrders
    {
        public const string Default = GroupName + ".SalesOrders";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    // E-invoices (P2-04)
    public static class EInvoices
    {
        public const string Default = GroupName + ".EInvoices";
        public const string Issue = Default + ".Issue";
        public const string Cancel = Default + ".Cancel";
        public const string Settings = Default + ".Settings";
    }

    public static class CustomerDebtLedgers
    {
        public const string Default = GroupName + ".CustomerDebtLedgers";
    }

    // Disputes (P1-03)
    public static class Disputes
    {
        public const string Default = GroupName + ".Disputes";
        public const string Manage = Default + ".Manage";
        public const string Settings = Default + ".Settings";
    }

    public static class DeductionReasons
    {
        public const string Default = GroupName + ".DeductionReasons";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
    }

    // Consent + PII (P1-09)
    public static class Consents
    {
        public const string Default = GroupName + ".Consents";
        public const string Manage = Default + ".Manage";
    }

    public static class PrivacyPolicies
    {
        public const string Default = GroupName + ".PrivacyPolicies";
        public const string Manage = Default + ".Manage";
    }

    public static class FarmerAccessLinks
    {
        public const string Default = GroupName + ".FarmerAccessLinks";
        public const string Issue = Default + ".Issue";
        public const string Revoke = Default + ".Revoke";
    }

    // Thông báo nông dân (P1-01)
    public static class Notifications
    {
        public const string Default = GroupName + ".Notifications";
        public const string Resend = Default + ".Resend";
        public const string Settings = Default + ".Settings";
    }

    public static class PriceBoard
    {
        public const string Default = GroupName + ".PriceBoard";
        public const string Publish = Default + ".Publish";
    }

    // Giá hẹn (P3-04)
    public static class PriceCommitments
    {
        public const string Default = GroupName + ".PriceCommitments";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Cancel = Default + ".Cancel";
    }

    // Dự báo thu hoạch (P3-06)
    public static class HarvestForecasts
    {
        public const string Default = GroupName + ".HarvestForecasts";
        public const string Manage = Default + ".Manage";
    }

    // Bảng kê thu mua không hoá đơn, mẫu 02/TNDN (P2-02)
    public static class PurchaseStatements
    {
        public const string Default = GroupName + ".PurchaseStatements";
        public const string Create = Default + ".Create";
        public const string Lock = Default + ".Lock";
        public const string Export = Default + ".Export";
    }

    // Nhật ký canh tác (P3-05)
    public static class FarmingDiary
    {
        public const string Default = GroupName + ".FarmingDiary";
        public const string Export = Default + ".Export";
    }

    public static class Pii
    {
        public const string Default = GroupName + ".Pii";
        public const string ViewFullPhone = Default + ".ViewFullPhone";
    }

    /// <summary>P2-08: quyền của chủ thể dữ liệu. Anonymize không cấp cho vai trò thường mặc định.</summary>
    public static class DataSubject
    {
        public const string Default = GroupName + ".DataSubject";
        public const string Export = Default + ".Export";
        public const string Anonymize = Default + ".Anonymize";
    }

    // Bản sao sổ giao dịch nông dân tự xuất (P3-07)
    public static class CreditStatements
    {
        public const string Default = GroupName + ".CreditStatements";
        public const string Revoke = Default + ".Revoke";
    }
}
