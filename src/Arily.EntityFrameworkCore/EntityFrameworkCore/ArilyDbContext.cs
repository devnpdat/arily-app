using Arily.Catalog;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.EInvoicing;
using Arily.Finance;
using Arily.Inventory;
using Arily.Notifications;
using Arily.Sales;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Arily.EntityFrameworkCore;

[ReplaceDbContext(typeof(IIdentityDbContext))]
[ReplaceDbContext(typeof(ITenantManagementDbContext))]
[ConnectionStringName("Default")]
public class ArilyDbContext :
    AbpDbContext<ArilyDbContext>,
    IIdentityDbContext,
    ITenantManagementDbContext
{
    #region ABP Identity & Tenant

    public DbSet<IdentityUser> Users { get; set; }
    public DbSet<IdentityRole> Roles { get; set; }
    public DbSet<IdentityClaimType> ClaimTypes { get; set; }
    public DbSet<OrganizationUnit> OrganizationUnits { get; set; }
    public DbSet<IdentitySecurityLog> SecurityLogs { get; set; }
    public DbSet<IdentityLinkUser> LinkUsers { get; set; }
    public DbSet<IdentityUserDelegation> UserDelegations { get; set; }
    public DbSet<IdentitySession> Sessions { get; set; }
    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<TenantConnectionString> TenantConnectionStrings { get; set; }

    #endregion

    #region Catalog

    public DbSet<ProductCategory> ProductCategories { get; set; }
    public DbSet<UnitOfMeasure> UnitOfMeasures { get; set; }
    public DbSet<Product> Products { get; set; }
    public DbSet<ProductGrade> ProductGrades { get; set; }

    #endregion

    #region CRM

    public DbSet<Farmer> Farmers { get; set; }
    public DbSet<FarmerGarden> FarmerGardens { get; set; }
    public DbSet<GardenCertification> GardenCertifications { get; set; }
    public DbSet<Customer> Customers { get; set; }

    #endregion

    #region Collection

    public DbSet<CollectionSession> CollectionSessions { get; set; }
    public DbSet<PurchaseOrder> PurchaseOrders { get; set; }
    public DbSet<PriceCommitment> PriceCommitments { get; set; }
    public DbSet<HarvestForecast> HarvestForecasts { get; set; }
    public DbSet<FarmingDiaryEntry> FarmingDiaryEntries { get; set; }
    public DbSet<FarmingDiaryAttachment> FarmingDiaryAttachments { get; set; }
    public DbSet<PurchaseOrderDetail> PurchaseOrderDetails { get; set; }
    public DbSet<WeighingTicket> WeighingTickets { get; set; }
    public DbSet<PurchaseAdvance> PurchaseAdvances { get; set; }
    public DbSet<ProductQualityRule> ProductQualityRules { get; set; }
    public DbSet<Arily.Scales.Scale> Scales { get; set; }

    #endregion

    #region Inventory

    public DbSet<Warehouse> Warehouses { get; set; }
    public DbSet<Lot> Lots { get; set; }
    public DbSet<LotTraceLink> LotTraceLinks { get; set; }
    public DbSet<LotLabTest> LotLabTests { get; set; }
    public DbSet<InventoryLot> InventoryLots { get; set; }

    #endregion

    #region Finance

    public DbSet<LossAdjustmentOrder> LossAdjustmentOrders { get; set; }
    public DbSet<FarmerDebtLedger> FarmerDebtLedgers { get; set; }
    public DbSet<FarmerPayment> FarmerPayments { get; set; }
    public DbSet<FarmerBankAccount> FarmerBankAccounts { get; set; }
    public DbSet<FarmerPaymentIntent> FarmerPaymentIntents { get; set; }
    public DbSet<BusinessExpense> BusinessExpenses { get; set; }
    public DbSet<PurchaseStatement> PurchaseStatements { get; set; }
    public DbSet<PurchaseStatementLine> PurchaseStatementLines { get; set; }
    public DbSet<CreditStatementIssue> CreditStatementIssues { get; set; }

    #endregion

    #region Sales

    public DbSet<SalesOrder> SalesOrders { get; set; }
    public DbSet<SalesOrderDetail> SalesOrderDetails { get; set; }
    public DbSet<CustomerDebtLedger> CustomerDebtLedgers { get; set; }
    public DbSet<EInvoice> EInvoices { get; set; }

    #endregion

    #region Disputes

    public DbSet<DeductionReason> DeductionReasons { get; set; }
    public DbSet<WeighingDeductionLine> WeighingDeductionLines { get; set; }
    public DbSet<Dispute> Disputes { get; set; }
    public DbSet<DisputeEvent> DisputeEvents { get; set; }
    public DbSet<TicketAcknowledgement> TicketAcknowledgements { get; set; }

    #endregion

    #region Consents

    public DbSet<ConsentRecord> ConsentRecords { get; set; }
    public DbSet<PrivacyPolicyVersion> PrivacyPolicyVersions { get; set; }

    #endregion

    #region FarmerLinks

    public DbSet<Arily.FarmerLinks.FarmerAccessLink> FarmerAccessLinks { get; set; }
    public DbSet<Arily.FarmerLinks.FarmerLinkAccessLog> FarmerLinkAccessLogs { get; set; }

    #endregion

    #region Notifications

    public DbSet<NotificationOutbox> NotificationOutbox { get; set; }
    public DbSet<NotificationLog> NotificationLogs { get; set; }
    public DbSet<TenantNotificationSetting> TenantNotificationSettings { get; set; }

    #endregion

    #region DataSubjects

    public DbSet<Arily.DataSubjects.DataSubjectRequest> DataSubjectRequests { get; set; }

    #endregion

    #region PriceBoard

    public DbSet<Arily.PriceBoard.PriceBoardEntry> PriceBoardEntries { get; set; }

    #endregion

    public ArilyDbContext(DbContextOptions<ArilyDbContext> options)
        : base(options)
    {
    }
    
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureFeatureManagement();
        builder.ConfigureTenantManagement();

        builder.ConfigureArily();
    }
}
