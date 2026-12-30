using Arily.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace Arily.Permissions;

public class ArilyPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var g = context.AddGroup(ArilyPermissions.GroupName, L("Permission:Arily"));

        // CRM
        AddCrud(g, ArilyPermissions.Farmers.Default, "Farmers");
        AddCrud(g, ArilyPermissions.FarmerGardens.Default, "FarmerGardens");
        AddCrud(g, ArilyPermissions.Customers.Default, "Customers");

        // Catalog
        AddCrud(g, ArilyPermissions.ProductCategories.Default, "ProductCategories");
        AddCrud(g, ArilyPermissions.UnitOfMeasures.Default, "UnitOfMeasures");
        AddCrud(g, ArilyPermissions.Products.Default, "Products");
        AddCrud(g, ArilyPermissions.ProductGrades.Default, "ProductGrades");

        // Collection
        AddCrud(g, ArilyPermissions.CollectionSessions.Default, "CollectionSessions");
        AddCrud(g, ArilyPermissions.PurchaseOrders.Default, "PurchaseOrders");

        var weighing = g.AddPermission(ArilyPermissions.WeighingTickets.Default, L("Permission:WeighingTickets"));
        weighing.AddChild(ArilyPermissions.WeighingTickets.Create, L("Permission:WeighingTickets.Create"));
        weighing.AddChild(ArilyPermissions.WeighingTickets.Delete, L("Permission:WeighingTickets.Delete"));

        AddCrud(g, ArilyPermissions.Scales.Default, "Scales");

        var advances = g.AddPermission(ArilyPermissions.PurchaseAdvances.Default, L("Permission:PurchaseAdvances"));
        advances.AddChild(ArilyPermissions.PurchaseAdvances.Create, L("Permission:PurchaseAdvances.Create"));
        advances.AddChild(ArilyPermissions.PurchaseAdvances.Delete, L("Permission:PurchaseAdvances.Delete"));

        // Inventory
        AddCrud(g, ArilyPermissions.Warehouses.Default, "Warehouses");

        var lots = g.AddPermission(ArilyPermissions.Lots.Default, L("Permission:Lots"));
        lots.AddChild(ArilyPermissions.Lots.Create, L("Permission:Lots.Create"));
        lots.AddChild(ArilyPermissions.Lots.Delete, L("Permission:Lots.Delete"));
        lots.AddChild(ArilyPermissions.Lots.Trace, L("Permission:Lots.Trace"));
        lots.AddChild(ArilyPermissions.Lots.LabTests, L("Permission:Lots.LabTests"));
        lots.AddChild(ArilyPermissions.Lots.EudrExport, L("Permission:Lots.EudrExport"));
        lots.AddChild(ArilyPermissions.Lots.EditOrigin, L("Permission:Lots.EditOrigin"));

        // Finance
        var lossAdj = g.AddPermission(ArilyPermissions.LossAdjustmentOrders.Default, L("Permission:LossAdjustmentOrders"));
        lossAdj.AddChild(ArilyPermissions.LossAdjustmentOrders.Create, L("Permission:LossAdjustmentOrders.Create"));
        lossAdj.AddChild(ArilyPermissions.LossAdjustmentOrders.Delete, L("Permission:LossAdjustmentOrders.Delete"));

        var farmerPayments = g.AddPermission(ArilyPermissions.FarmerPayments.Default, L("Permission:FarmerPayments"));
        farmerPayments.AddChild(ArilyPermissions.FarmerPayments.Create, L("Permission:FarmerPayments.Create"));
        farmerPayments.AddChild(ArilyPermissions.FarmerPayments.Delete, L("Permission:FarmerPayments.Delete"));

        var bankAccounts = g.AddPermission(ArilyPermissions.FarmerBankAccounts.Default, L("Permission:FarmerBankAccounts"));
        bankAccounts.AddChild(ArilyPermissions.FarmerBankAccounts.Manage, L("Permission:FarmerBankAccounts.Manage"));

        var paymentIntents = g.AddPermission(ArilyPermissions.FarmerPaymentIntents.Default, L("Permission:FarmerPaymentIntents"));
        paymentIntents.AddChild(ArilyPermissions.FarmerPaymentIntents.Create, L("Permission:FarmerPaymentIntents.Create"));
        paymentIntents.AddChild(ArilyPermissions.FarmerPaymentIntents.Confirm, L("Permission:FarmerPaymentIntents.Confirm"));
        paymentIntents.AddChild(ArilyPermissions.FarmerPaymentIntents.Cancel, L("Permission:FarmerPaymentIntents.Cancel"));

        var qualityRules = g.AddPermission(ArilyPermissions.ProductQualityRules.Default, L("Permission:ProductQualityRules"));
        qualityRules.AddChild(ArilyPermissions.ProductQualityRules.Manage, L("Permission:ProductQualityRules.Manage"));

        var businessLedger = g.AddPermission(ArilyPermissions.BusinessLedger.Default, L("Permission:BusinessLedger"));
        businessLedger.AddChild(ArilyPermissions.BusinessLedger.ManageExpenses, L("Permission:BusinessLedger.ManageExpenses"));

        g.AddPermission(ArilyPermissions.FarmerDebtLedgers.Default, L("Permission:FarmerDebtLedgers"));

        // Sales
        AddCrud(g, ArilyPermissions.SalesOrders.Default, "SalesOrders");
        g.AddPermission(ArilyPermissions.CustomerDebtLedgers.Default, L("Permission:CustomerDebtLedgers"));

        // E-invoices (P2-04)
        var eInvoices = g.AddPermission(ArilyPermissions.EInvoices.Default, L("Permission:EInvoices"));
        eInvoices.AddChild(ArilyPermissions.EInvoices.Issue, L("Permission:EInvoices.Issue"));
        eInvoices.AddChild(ArilyPermissions.EInvoices.Cancel, L("Permission:EInvoices.Cancel"));
        eInvoices.AddChild(ArilyPermissions.EInvoices.Settings, L("Permission:EInvoices.Settings"));

        // Disputes (P1-03)
        var disputes = g.AddPermission(ArilyPermissions.Disputes.Default, L("Permission:Disputes"));
        disputes.AddChild(ArilyPermissions.Disputes.Manage, L("Permission:Disputes.Manage"));
        disputes.AddChild(ArilyPermissions.Disputes.Settings, L("Permission:Disputes.Settings"));

        var deductionReasons = g.AddPermission(ArilyPermissions.DeductionReasons.Default, L("Permission:DeductionReasons"));
        deductionReasons.AddChild(ArilyPermissions.DeductionReasons.Create, L("Permission:DeductionReasons.Create"));
        deductionReasons.AddChild(ArilyPermissions.DeductionReasons.Edit, L("Permission:DeductionReasons.Edit"));

        // Consent + PII (P1-09)
        var consents = g.AddPermission(ArilyPermissions.Consents.Default, L("Permission:Consents"));
        consents.AddChild(ArilyPermissions.Consents.Manage, L("Permission:Consents.Manage"));

        var policies = g.AddPermission(ArilyPermissions.PrivacyPolicies.Default, L("Permission:PrivacyPolicies"));
        policies.AddChild(ArilyPermissions.PrivacyPolicies.Manage, L("Permission:PrivacyPolicies.Manage"));

        // Thông báo nông dân (P1-01)
        var notifications = g.AddPermission(ArilyPermissions.Notifications.Default, L("Permission:Notifications"));
        notifications.AddChild(ArilyPermissions.Notifications.Resend, L("Permission:Notifications.Resend"));
        notifications.AddChild(ArilyPermissions.Notifications.Settings, L("Permission:Notifications.Settings"));

        g.AddPermission(ArilyPermissions.Pii.ViewFullPhone, L("Permission:Pii.ViewFullPhone"));

        // Quyền của chủ thể dữ liệu (P2-08)
        var dataSubject = g.AddPermission(ArilyPermissions.DataSubject.Default, L("Permission:DataSubject"));
        dataSubject.AddChild(ArilyPermissions.DataSubject.Export, L("Permission:DataSubject.Export"));
        dataSubject.AddChild(ArilyPermissions.DataSubject.Anonymize, L("Permission:DataSubject.Anonymize"));

        // Link xem công nợ cho nông dân (P1-02)
        var farmerLinks = g.AddPermission(ArilyPermissions.FarmerAccessLinks.Default, L("Permission:FarmerAccessLinks"));
        farmerLinks.AddChild(ArilyPermissions.FarmerAccessLinks.Issue, L("Permission:FarmerAccessLinks.Issue"));
        farmerLinks.AddChild(ArilyPermissions.FarmerAccessLinks.Revoke, L("Permission:FarmerAccessLinks.Revoke"));

        // Bảng giá niêm yết (P1-05)
        var priceBoard = g.AddPermission(ArilyPermissions.PriceBoard.Default, L("Permission:PriceBoard"));
        priceBoard.AddChild(ArilyPermissions.PriceBoard.Publish, L("Permission:PriceBoard.Publish"));

        // Giá hẹn (P3-04)
        var priceCommitments = g.AddPermission(ArilyPermissions.PriceCommitments.Default, L("Permission:PriceCommitments"));
        priceCommitments.AddChild(ArilyPermissions.PriceCommitments.Create, L("Permission:PriceCommitments.Create"));
        priceCommitments.AddChild(ArilyPermissions.PriceCommitments.Edit, L("Permission:PriceCommitments.Edit"));
        priceCommitments.AddChild(ArilyPermissions.PriceCommitments.Cancel, L("Permission:PriceCommitments.Cancel"));

        // Dự báo thu hoạch (P3-06)
        var harvestForecasts = g.AddPermission(ArilyPermissions.HarvestForecasts.Default, L("Permission:HarvestForecasts"));
        harvestForecasts.AddChild(ArilyPermissions.HarvestForecasts.Manage, L("Permission:HarvestForecasts.Manage"));

        // Bảng kê thu mua không hoá đơn (P2-02)
        var purchaseStatements = g.AddPermission(ArilyPermissions.PurchaseStatements.Default, L("Permission:PurchaseStatements"));
        purchaseStatements.AddChild(ArilyPermissions.PurchaseStatements.Create, L("Permission:PurchaseStatements.Create"));
        purchaseStatements.AddChild(ArilyPermissions.PurchaseStatements.Lock, L("Permission:PurchaseStatements.Lock"));
        purchaseStatements.AddChild(ArilyPermissions.PurchaseStatements.Export, L("Permission:PurchaseStatements.Export"));
        // Nhật ký canh tác (P3-05)
        var farmingDiary = g.AddPermission(ArilyPermissions.FarmingDiary.Default, L("Permission:FarmingDiary"));
        farmingDiary.AddChild(ArilyPermissions.FarmingDiary.Export, L("Permission:FarmingDiary.Export"));

        // Bản sao sổ giao dịch nông dân tự xuất (P3-07)
        var creditStatements = g.AddPermission(ArilyPermissions.CreditStatements.Default, L("Permission:CreditStatements"));
        creditStatements.AddChild(ArilyPermissions.CreditStatements.Revoke, L("Permission:CreditStatements.Revoke"));
    }

    private static void AddCrud(PermissionGroupDefinition g, string defaultPerm, string name)
    {
        var p = g.AddPermission(defaultPerm, L($"Permission:{name}"));
        p.AddChild(defaultPerm + ".Create", L($"Permission:{name}.Create"));
        p.AddChild(defaultPerm + ".Edit",   L($"Permission:{name}.Edit"));
        p.AddChild(defaultPerm + ".Delete", L($"Permission:{name}.Delete"));
    }

    private static LocalizableString L(string name)
        => LocalizableString.Create<ArilyResource>(name);
}
