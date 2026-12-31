using Arily.Catalog;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.EInvoicing;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Arily.Inventory;
using Arily.Notifications;
using Arily.Privacy;
using Arily.Sales;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Arily.EntityFrameworkCore;

public static class ArilyDbContextModelBuilderExtensions
{
    public static void ConfigureArily(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.ConfigureCatalog();
        builder.ConfigureCrm();
        builder.ConfigureCollection();
        builder.ConfigureInventory();
        builder.ConfigureFinance();
        builder.ConfigureSales();
        builder.ConfigureDisputes();
        builder.ConfigureConsents();
        builder.ConfigureFarmerLinks();
        builder.ConfigureNotifications();
        builder.ConfigurePriceBoard();
        builder.ConfigureDataSubjects();
        builder.ConfigureCreditStatements();
    }

    // ──────────────────────────────────────────────
    // DATA SUBJECT REQUESTS (P2-08)
    // ──────────────────────────────────────────────
    public static void ConfigureDataSubjects(this ModelBuilder builder)
    {
        builder.Entity<Arily.DataSubjects.DataSubjectRequest>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "DataSubjectRequests", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Type).HasConversion<int>();
            b.Property(x => x.Note).HasMaxLength(Arily.DataSubjects.DataSubjectRequest.NoteMaxLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.RequestedAt });
        });
    }

    // ──────────────────────────────────────────────
    // CREDIT STATEMENTS (P3-07)
    // ──────────────────────────────────────────────
    public static void ConfigureCreditStatements(this ModelBuilder builder)
    {
        builder.Entity<CreditStatementIssue>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "CreditStatementIssues", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.ReferenceNo).IsRequired().HasMaxLength(CreditStatementIssue.ReferenceNoMaxLength);
            b.Property(x => x.PayloadHash).IsRequired().HasMaxLength(CreditStatementIssue.PayloadHashLength);
            b.Property(x => x.Signature).IsRequired().HasMaxLength(CreditStatementIssue.SignatureMaxLength);
            b.Property(x => x.RevokeReason).HasMaxLength(CreditStatementIssue.RevokeReasonMaxLength);
            b.Property(x => x.TotalGoodsAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.TotalPaidAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.EndingBalance).HasColumnType("numeric(18,2)");
            // Số tham chiếu duy nhất toàn hệ thống (trang xác minh công khai tra không có tenant).
            b.HasIndex(x => x.ReferenceNo).IsUnique().HasDatabaseName("UX_CreditStatementIssues_ReferenceNo");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.IssuedAt });
        });
    }

    // ──────────────────────────────────────────────
    // PRICE BOARD (P1-05)
    // ──────────────────────────────────────────────
    public static void ConfigurePriceBoard(this ModelBuilder builder)
    {
        builder.Entity<Arily.PriceBoard.PriceBoardEntry>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PriceBoardEntries", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Grade).IsRequired().HasMaxLength(Arily.PriceBoard.PriceBoardEntry.GradeMaxLength);
            b.Property(x => x.Note).HasMaxLength(Arily.PriceBoard.PriceBoardEntry.NoteMaxLength);
            b.Property(x => x.UnitPricePerKg).HasColumnType("numeric(18,0)");
            b.HasIndex(x => new { x.TenantId, x.ProductId, x.EffectiveDate, x.SessionNo, x.Grade, x.Version })
                .IsUnique()
                .HasDatabaseName("UX_PriceBoardEntries_Key_Version");
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL")
                .HasDatabaseName("UX_PriceBoardEntries_ClientRequestId");
        });
    }

    // ──────────────────────────────────────────────
    // FARMER LINKS (P1-02)
    // ──────────────────────────────────────────────
    public static void ConfigureFarmerLinks(this ModelBuilder builder)
    {
        builder.Entity<FarmerAccessLink>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerAccessLinks", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TokenHash).IsRequired().HasMaxLength(FarmerAccessLink.TokenHashLength);
            b.Property(x => x.TokenPrefix).IsRequired().HasMaxLength(FarmerAccessLink.TokenPrefixLength);
            b.Property(x => x.RevokeReason).HasMaxLength(FarmerAccessLink.RevokeReasonMaxLength);
            // Unique toàn cục (không kèm TenantId): tra link ẩn danh theo hash.
            b.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("UX_FarmerAccessLinks_TokenHash");
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId }).IsUnique().HasDatabaseName("UX_FarmerAccessLinks_ClientRequestId");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.ExpiresAt }).HasDatabaseName("IX_FarmerAccessLinks_Farmer_ExpiresAt");
        });

        builder.Entity<FarmerLinkAccessLog>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerLinkAccessLogs", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.IpHash).HasMaxLength(FarmerLinkAccessLog.IpHashMaxLength);
            b.Property(x => x.UserAgent).HasMaxLength(FarmerLinkAccessLog.UserAgentMaxLength);
            b.HasIndex(x => new { x.TenantId, x.LinkId, x.CreationTime }).HasDatabaseName("IX_FarmerLinkAccessLogs_Link_Time");
        });
    }

    // ──────────────────────────────────────────────
    // NOTIFICATIONS (P1-01)
    // ──────────────────────────────────────────────
    public static void ConfigureNotifications(this ModelBuilder builder)
    {
        builder.Entity<NotificationOutbox>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "NotificationOutbox", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.IdempotencyKey).IsRequired().HasMaxLength(NotificationOutbox.IdempotencyKeyMaxLength);
            b.Property(x => x.TemplateCode).IsRequired().HasMaxLength(NotificationOutbox.TemplateCodeMaxLength);
            b.Property(x => x.SubjectType).IsRequired().HasMaxLength(NotificationOutbox.SubjectTypeMaxLength);
            b.Property(x => x.RecipientEncrypted).IsRequired();
            b.Property(x => x.RecipientHash).IsRequired().HasMaxLength(NotificationOutbox.RecipientHashLength);
            b.Property(x => x.RecipientMasked).IsRequired().HasMaxLength(NotificationOutbox.RecipientMaskedMaxLength);
            b.Property(x => x.PayloadJson).IsRequired();
            b.Property(x => x.LastError).HasMaxLength(NotificationOutbox.LastErrorMaxLength);
            b.Property(x => x.ProviderMessageId).HasMaxLength(NotificationOutbox.ProviderMessageIdMaxLength);
            b.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique().HasDatabaseName("UX_NotificationOutbox_IdempotencyKey");
            b.HasIndex(x => new { x.TenantId, x.Status, x.NextAttemptAt }).HasDatabaseName("IX_NotificationOutbox_Status_NextAttemptAt");
            b.HasIndex(x => new { x.TenantId, x.SubjectType, x.SubjectId }).HasDatabaseName("IX_NotificationOutbox_Subject");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.CreationTime }).HasDatabaseName("IX_NotificationOutbox_Farmer_CreationTime");
        });

        builder.Entity<NotificationLog>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "NotificationLogs", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.ProviderCode).HasMaxLength(NotificationLog.ProviderCodeMaxLength);
            b.Property(x => x.ProviderMessage).HasMaxLength(NotificationLog.ProviderMessageMaxLength);
            b.Property(x => x.RecipientHash).IsRequired().HasMaxLength(NotificationOutbox.RecipientHashLength);
            b.Property(x => x.CostVnd).HasPrecision(18, 0);
            b.HasIndex(x => new { x.TenantId, x.OutboxId }).HasDatabaseName("IX_NotificationLogs_Outbox");
            b.HasIndex(x => new { x.TenantId, x.CreationTime }).HasDatabaseName("IX_NotificationLogs_CreationTime");
        });

        builder.Entity<TenantNotificationSetting>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "TenantNotificationSettings", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.EnabledChannelsOrder).IsRequired().HasMaxLength(TenantNotificationSetting.ChannelsOrderMaxLength);
            b.Property(x => x.ZnsOaId).HasMaxLength(TenantNotificationSetting.ZnsOaIdMaxLength);
            b.Property(x => x.ZnsTemplateIdTicket).HasMaxLength(TenantNotificationSetting.ZnsTemplateIdMaxLength);
            b.Property(x => x.ZnsTemplateIdDebtLink).HasMaxLength(TenantNotificationSetting.ZnsTemplateIdMaxLength);
            b.Property(x => x.ZnsTemplateIdDisputeResult).HasMaxLength(TenantNotificationSetting.ZnsTemplateIdMaxLength);
            b.Property(x => x.ZnsTemplateIdPriceAlert).HasMaxLength(TenantNotificationSetting.ZnsTemplateIdMaxLength);
            b.Property(x => x.PriceAlertEnabled).HasDefaultValue(false);
            b.Property(x => x.ZnsTokenStatus).HasDefaultValue(ZnsTokenStatus.Ok);
            b.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("UX_TenantNotificationSettings_Tenant");
        });
    }

    // ──────────────────────────────────────────────
    // CONSENTS (P1-09)
    // ──────────────────────────────────────────────
    public static void ConfigureConsents(this ModelBuilder builder)
    {
        builder.Entity<PrivacyPolicyVersion>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PrivacyPolicyVersions", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Title).IsRequired().HasMaxLength(PrivacyPolicyVersion.TitleMaxLength);
            b.Property(x => x.ContentHash).IsRequired().HasMaxLength(PrivacyPolicyVersion.ContentHashLength);
            b.Property(x => x.ContentText).IsRequired().HasMaxLength(PrivacyPolicyVersion.ContentTextMaxLength);
            b.Property(x => x.PurposesJson).HasMaxLength(PrivacyPolicyVersion.PurposesJsonMaxLength);
            b.HasIndex(x => new { x.TenantId, x.VersionNo }).IsUnique().HasDatabaseName("UX_PrivacyPolicyVersions_VersionNo");
            b.HasIndex(x => x.TenantId)
                .IsUnique()
                .HasFilter("\"IsCurrent\" = true AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_PrivacyPolicyVersions_Current");
        });

        builder.Entity<ConsentRecord>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "ConsentRecords", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.EvidenceBlobName).HasMaxLength(ConsentRecord.EvidenceBlobNameMaxLength);
            b.Property(x => x.EvidenceNote).HasMaxLength(ConsentRecord.EvidenceNoteMaxLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.Purpose, x.Channel }).HasDatabaseName("IX_ConsentRecords_Farmer_Purpose_Channel");
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId }).IsUnique().HasDatabaseName("UX_ConsentRecords_ClientRequestId");
        });
    }

    // ──────────────────────────────────────────────
    // DISPUTES (P1-03)
    // ──────────────────────────────────────────────
    private static void ConfigureDisputes(this ModelBuilder builder)
    {
        builder.Entity<DeductionReason>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "DeductionReasons", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(DeductionReason.CodeMaxLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(DeductionReason.NameMaxLength);
            b.Property(x => x.ExplainTemplate).HasMaxLength(DeductionReason.ExplainTemplateMaxLength);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_DeductionReasons_Code");
        });

        builder.Entity<WeighingDeductionLine>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "WeighingDeductionLines", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.ReasonCode).IsRequired().HasMaxLength(DeductionReason.CodeMaxLength);
            b.Property(x => x.QuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.Percent).HasColumnType("numeric(7,4)");
            b.Property(x => x.Amount).HasColumnType("numeric(18,0)");
            b.Property(x => x.Note).HasMaxLength(WeighingDeductionLine.NoteMaxLength);
            b.HasIndex(x => new { x.TenantId, x.WeighingTicketId });
        });

        builder.Entity<Dispute>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Disputes", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.DisputeNo).IsRequired().HasMaxLength(Dispute.DisputeNoMaxLength);
            b.Property(x => x.FarmerNote).HasMaxLength(Dispute.FarmerNoteMaxLength);
            b.Property(x => x.ResolutionNote).HasMaxLength(Dispute.ResolutionNoteMaxLength);
            b.HasIndex(x => new { x.TenantId, x.DisputeNo }).IsUnique()
                .HasDatabaseName("UX_Disputes_DisputeNo");
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId }).IsUnique()
                .HasDatabaseName("UX_Disputes_ClientRequestId");
            b.HasIndex(x => new { x.TenantId, x.Status, x.DueAt });
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.SubjectType, x.SubjectId });
            b.HasIndex(x => new { x.TenantId, x.PurchaseOrderId });
        });

        builder.Entity<DisputeEvent>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "DisputeEvents", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Note).HasMaxLength(DisputeEvent.NoteMaxLength);
            b.HasIndex(x => new { x.TenantId, x.DisputeId });
        });

        builder.Entity<TicketAcknowledgement>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "TicketAcknowledgements", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.HasIndex(x => new { x.TenantId, x.WeighingTicketId, x.FarmerId }).IsUnique()
                .HasDatabaseName("UX_TicketAcknowledgements_Ticket_Farmer");
        });
    }

    // ──────────────────────────────────────────────
    // CATALOG
    // ──────────────────────────────────────────────
    private static void ConfigureCatalog(this ModelBuilder builder)
    {
        builder.Entity<ProductCategory>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "ProductCategories", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.Name).IsRequired().HasMaxLength(200);
            b.Property(x => x.Description).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<UnitOfMeasure>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "UnitOfMeasures", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(20);
            b.Property(x => x.Name).IsRequired().HasMaxLength(100);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<ProductGrade>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "ProductGrades", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(20);
            b.Property(x => x.Name).IsRequired().HasMaxLength(100);
            b.HasIndex(x => new { x.TenantId, x.ProductId, x.Code }).IsUnique();
        });

        builder.Entity<Product>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Products", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.Name).IsRequired().HasMaxLength(200);
            b.Property(x => x.DefaultLossRate).HasColumnType("numeric(8,4)");
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.HsCode).HasMaxLength(Product.MaxHsCodeLength);
            b.Property(x => x.RequiresLabTestForChina).HasDefaultValue(true);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Status });
        });
    }

    // ──────────────────────────────────────────────
    // CRM
    // ──────────────────────────────────────────────
    private static void ConfigureCrm(this ModelBuilder builder)
    {
        builder.Entity<Farmer>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Farmers", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.FullName).IsRequired().HasMaxLength(200);
            b.Property(x => x.NickName).HasMaxLength(100);
            b.Property(x => x.PhoneNumber).IsRequired().HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiValueConverter());
            b.Property(x => x.PhoneHash).HasMaxLength(PiiColumns.HashLength);
            b.Property(x => x.ProvinceCode).HasMaxLength(20);
            b.Property(x => x.DistrictCode).HasMaxLength(20);
            b.Property(x => x.WardCode).HasMaxLength(20);
            // W-18 #2: DTO cho 500 ký tự (tới ~2000 byte UTF-8), bản mã vượt 512 nên dùng text.
            b.Property(x => x.Address).HasColumnType(PiiColumns.LongTextColumnType)
                .HasConversion(new PiiValueConverter());
            // P1-11c: toạ độ nông dân mã hoá ở mức cột (double precision -> varchar).
            b.Property(x => x.Latitude).HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiDoubleValueConverter());
            b.Property(x => x.Longitude).HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiDoubleValueConverter());
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.ClientRequestId).HasMaxLength(64);
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_Farmers_ClientRequestId");
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.PhoneHash });
            b.HasIndex(x => new { x.TenantId, x.Status });
        });

        builder.Entity<FarmerGarden>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerGardens", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.GardenName).IsRequired().HasMaxLength(200);
            b.Property(x => x.AreaHectare).HasColumnType("numeric(10,4)");
            b.Property(x => x.EstimatedYieldKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.Address).HasMaxLength(500);
            b.Property(x => x.Note).HasMaxLength(1000);
            // P1-11c: toạ độ tâm và polygon mã hoá ở mức cột. Polygon giữ kiểu text (bản mã của 64 KB vẫn đủ).
            b.Property(x => x.Latitude).HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiDoubleValueConverter());
            b.Property(x => x.Longitude).HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiDoubleValueConverter());
            b.Property(x => x.BoundaryGeoJson).HasColumnType("text")
                .HasConversion(new PiiValueConverter());
            b.Property(x => x.BoundaryAreaHectare).HasColumnType("numeric(18,4)");
            b.Property(x => x.GrowingAreaCode).HasMaxLength(50);
            b.Property(x => x.DeforestationFreeDeclarationSource).HasConversion<int?>();
            b.Property(x => x.DeforestationFreeEvidenceRef).HasMaxLength(FarmerGarden.MaxEvidenceRefLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            // Không unique: nhiều hộ có thể chung một vùng trồng.
            b.HasIndex(x => new { x.TenantId, x.GrowingAreaCode }).HasDatabaseName("IX_FarmerGardens_Tenant_GrowingAreaCode");
        });

        builder.Entity<GardenCertification>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "GardenCertifications", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.CertificateNo).IsRequired().HasMaxLength(GardenCertification.MaxCertificateNoLength);
            b.Property(x => x.IssuedBy).HasMaxLength(GardenCertification.MaxIssuedByLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerGardenId, x.Type, x.CertificateNo }).IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_GardenCertifications_Tenant_Garden_Type_No");
            b.HasIndex(x => new { x.TenantId, x.ExpiryDate }).HasDatabaseName("IX_GardenCertifications_Tenant_Expiry");
        });

        builder.Entity<LotLabTest>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "LotLabTests", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.LabName).IsRequired().HasMaxLength(LotLabTest.MaxLabNameLength);
            b.Property(x => x.ReportNo).IsRequired().HasMaxLength(LotLabTest.MaxReportNoLength);
            b.Property(x => x.Unit).HasMaxLength(LotLabTest.MaxUnitLength);
            b.Property(x => x.Note).HasMaxLength(LotLabTest.MaxNoteLength);
            b.Property(x => x.ResultValue).HasColumnType("numeric(18,6)");
            b.Property(x => x.LimitValue).HasColumnType("numeric(18,6)");
            b.HasIndex(x => new { x.TenantId, x.LotId, x.Analyte, x.ReportNo }).IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_LotLabTests_Tenant_Lot_Analyte_ReportNo");
            b.HasIndex(x => new { x.TenantId, x.LotId }).HasDatabaseName("IX_LotLabTests_Tenant_Lot");
        });

        builder.Entity<BusinessExpense>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "BusinessExpenses", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,0)");
            b.Property(x => x.Category).HasConversion<int>();
            b.Property(x => x.Note).HasMaxLength(BusinessExpense.MaxNoteLength);
            b.Property(x => x.ReferenceNo).HasMaxLength(BusinessExpense.MaxReferenceNoLength);
            b.HasIndex(x => new { x.TenantId, x.ExpenseDate }).HasDatabaseName("IX_BusinessExpenses_Tenant_Date");
        });

        builder.Entity<PurchaseStatement>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PurchaseStatements", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.No).IsRequired().HasMaxLength(PurchaseStatement.NoMaxLength);
            b.Property(x => x.Status).HasConversion<int>();
            b.Property(x => x.PlaceOfPurchase).HasMaxLength(PurchaseStatement.PlaceMaxLength);
            b.Property(x => x.PreparedByName).HasMaxLength(PurchaseStatement.PreparedByNameMaxLength);
            b.Property(x => x.TotalAmount).HasColumnType("numeric(18,0)");
            b.HasIndex(x => new { x.TenantId, x.No }).IsUnique().HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_PurchaseStatements_Tenant_No");
            b.HasIndex(x => new { x.TenantId, x.PeriodFrom })
                .HasDatabaseName("IX_PurchaseStatements_Tenant_PeriodFrom");
        });

        builder.Entity<PurchaseStatementLine>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PurchaseStatementLines", ArilyConsts.DbSchema);
            b.Property(x => x.SellerName).IsRequired().HasMaxLength(PurchaseStatementLine.SellerNameMaxLength);
            b.Property(x => x.SellerAddress).HasMaxLength(PurchaseStatementLine.AddressMaxLength);
            b.Property(x => x.ItemName).IsRequired().HasMaxLength(PurchaseStatementLine.ItemNameMaxLength);
            b.Property(x => x.QuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.UnitPrice).HasColumnType("numeric(18,2)");
            b.Property(x => x.Amount).HasColumnType("numeric(18,0)");
            // PurchaseStatement không có collection Lines (dòng được quản lý qua repository riêng) nên chỉ khai báo FK một chiều.
            b.HasOne<PurchaseStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.StatementId }).HasDatabaseName("IX_PurchaseStatementLines_Tenant_Statement");
            // Một đơn mua chỉ thuộc tối đa một bảng kê đã khoá: LockedPurchaseOrderId chỉ có giá trị khi bảng kê Locked.
            b.HasIndex(x => new { x.TenantId, x.LockedPurchaseOrderId }).IsUnique()
                .HasFilter("\"LockedPurchaseOrderId\" IS NOT NULL")
                .HasDatabaseName("UX_PurchaseStatementLines_Tenant_LockedOrder");
        });

        builder.Entity<Customer>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Customers", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.FullName).IsRequired().HasMaxLength(200);
            b.Property(x => x.PhoneNumber).HasMaxLength(PiiColumns.MaxLength)
                .HasConversion(new PiiValueConverter());
            b.Property(x => x.PhoneHash).HasMaxLength(PiiColumns.HashLength);
            b.HasIndex(x => new { x.TenantId, x.PhoneHash });
            b.Property(x => x.Email).HasMaxLength(200);
            b.Property(x => x.CustomerType).HasMaxLength(50);
            b.Property(x => x.ProvinceCode).HasMaxLength(20);
            b.Property(x => x.DistrictCode).HasMaxLength(20);
            b.Property(x => x.Address).HasColumnType(PiiColumns.LongTextColumnType)
                .HasConversion(new PiiValueConverter());
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.TaxCode).HasMaxLength(Customer.TaxCodeMaxLength);
            b.Property(x => x.LegalName).HasMaxLength(Customer.LegalNameMaxLength);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasIndex(x => new { x.TenantId, x.TaxCode });
        });
    }

    // ──────────────────────────────────────────────
    // COLLECTION
    // ──────────────────────────────────────────────
    private static void ConfigureCollection(this ModelBuilder builder)
    {
        builder.Entity<CollectionSession>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "CollectionSessions", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.Name).IsRequired().HasMaxLength(200);
            b.Property(x => x.RegionProvinceCode).HasMaxLength(20);
            b.Property(x => x.RegionDistrictCode).HasMaxLength(20);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasIndex(x => new { x.TenantId, x.SessionDate });
        });

        builder.Entity<PurchaseOrder>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PurchaseOrders", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.OrderNo).IsRequired().HasMaxLength(50);
            b.Property(x => x.ExpectedQuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.UnitPrice).HasColumnType("numeric(18,2)");
            b.Property(x => x.GrossAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.AdvanceAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.LossAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.NetPayableAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.CancelReason).HasMaxLength(PurchaseOrder.CancelReasonMaxLength);
            b.HasIndex(x => new { x.TenantId, x.OrderNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.SessionId });
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasMany(x => x.Details).WithOne().HasForeignKey(x => x.PurchaseOrderId).IsRequired();
        });

        builder.Entity<PriceCommitment>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PriceCommitments", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.No).IsRequired().HasMaxLength(PriceCommitment.NoMaxLength);
            b.Property(x => x.PricePerKg).HasColumnType("numeric(18,2)");
            b.Property(x => x.EstimatedKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.Note).HasMaxLength(PriceCommitment.NoteMaxLength);
            b.Property(x => x.RejectReason).HasMaxLength(PriceCommitment.RejectReasonMaxLength);
            b.Property(x => x.CancelReason).HasMaxLength(PriceCommitment.CancelReasonMaxLength);
            b.Property(x => x.ConfirmedIpHash).HasMaxLength(PriceCommitment.IpHashMaxLength);
            b.HasIndex(x => new { x.TenantId, x.No }).IsUnique().HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_PriceCommitments_No");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.ProductId, x.Status })
                .HasDatabaseName("IX_PriceCommitments_Farmer_Product_Status");
        });

        builder.Entity<HarvestForecast>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "HarvestForecasts", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.EstimatedKg).HasColumnType("numeric(18,2)");
            b.Property(x => x.Note).HasMaxLength(HarvestForecast.NoteMaxLength);
            b.Property(x => x.ReportedIpHash).HasMaxLength(HarvestForecast.IpHashMaxLength);
            b.HasIndex(x => new { x.TenantId, x.ExpectedFrom })
                .HasDatabaseName("IX_HarvestForecasts_ExpectedFrom");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.Status })
                .HasDatabaseName("IX_HarvestForecasts_Farmer_Status");
        });

        builder.Entity<FarmingDiaryEntry>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmingDiaryEntries", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Note).HasMaxLength(FarmingDiaryEntry.NoteMaxLength);
            b.Property(x => x.InputName).HasMaxLength(FarmingDiaryEntry.ProductNameMaxLength);
            b.Property(x => x.Dosage).HasMaxLength(FarmingDiaryEntry.DosageMaxLength);
            b.Property(x => x.ReportedIpHash).HasMaxLength(FarmingDiaryEntry.IpHashMaxLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.PerformedOn })
                .HasDatabaseName("IX_FarmingDiaryEntries_Farmer_Date");
            b.HasIndex(x => new { x.TenantId, x.GardenId, x.PerformedOn })
                .HasDatabaseName("IX_FarmingDiaryEntries_Garden_Date");
        });

        builder.Entity<FarmingDiaryAttachment>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmingDiaryAttachments", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.StorageKey).IsRequired().HasMaxLength(FarmingDiaryAttachment.StorageKeyMaxLength);
            b.Property(x => x.ContentType).IsRequired().HasMaxLength(FarmingDiaryAttachment.ContentTypeMaxLength);
            b.Property(x => x.Sha256).IsRequired().HasMaxLength(FarmingDiaryAttachment.Sha256Length);
            b.Property(x => x.Transcript).HasMaxLength(FarmingDiaryAttachment.TranscriptMaxLength);
            b.HasIndex(x => new { x.TenantId, x.EntryId })
                .HasDatabaseName("IX_FarmingDiaryAttachments_Entry");
        });

        builder.Entity<PurchaseOrderDetail>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PurchaseOrderDetails", ArilyConsts.DbSchema);
            b.HasKey(x => x.Id);
            b.Property(x => x.GradeName).HasMaxLength(100);
            b.Property(x => x.QuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.UnitPrice).HasColumnType("numeric(18,2)");
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.Note).HasMaxLength(500);
        });

        builder.Entity<WeighingTicket>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "WeighingTickets", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TicketNo).IsRequired().HasMaxLength(50);
            b.Property(x => x.GrossWeightKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.TareWeightKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.NetWeightKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.ImpurityPercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.MoisturePercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.ImpurityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.MoistureKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.PayableWeightKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.StandardMoisturePercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.MoistureExemptThresholdPercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.Note).HasMaxLength(500);
            b.Property(x => x.ClientRequestId).HasMaxLength(64);
            b.Property(x => x.ScaleCode).HasMaxLength(32);
            b.Property(x => x.InputUnit).HasConversion<int>().HasDefaultValue(Arily.Enums.WeightUnit.Kg);
            b.HasIndex(x => new { x.TenantId, x.PurchaseOrderId });
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_WeighingTickets_ClientRequestId");
        });

        builder.Entity<Arily.Scales.Scale>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Scales", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(Arily.Scales.Scale.CodeMaxLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(Arily.Scales.Scale.NameMaxLength);
            b.Property(x => x.SerialNumber).HasMaxLength(Arily.Scales.Scale.TextMaxLength);
            b.Property(x => x.VerificationCertificateNo).HasMaxLength(Arily.Scales.Scale.TextMaxLength);
            b.Property(x => x.MaxCapacityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.DivisionKg).HasColumnType("numeric(18,4)");
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_Scales_Tenant_Code");
        });

        builder.Entity<ProductQualityRule>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "ProductQualityRules", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.StandardMoisturePercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.MoistureExemptThresholdPercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.WarnImpurityPercent).HasColumnType("numeric(5,2)");
            b.Property(x => x.WarnMoisturePercent).HasColumnType("numeric(5,2)");
            b.HasIndex(x => new { x.TenantId, x.ProductId })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_ProductQualityRules_Tenant_Product");
        });

        builder.Entity<PurchaseAdvance>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "PurchaseAdvances", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaymentMethod).HasConversion<int>();
            b.Property(x => x.Note).HasMaxLength(500);
            b.Property(x => x.ClientRequestId).HasMaxLength(64);
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_PurchaseAdvances_ClientRequestId");
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.PurchaseOrderId });
        });
    }

    // ──────────────────────────────────────────────
    // INVENTORY
    // ──────────────────────────────────────────────
    private static void ConfigureInventory(this ModelBuilder builder)
    {
        builder.Entity<Warehouse>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Warehouses", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(50);
            b.Property(x => x.Name).IsRequired().HasMaxLength(200);
            b.Property(x => x.Address).HasMaxLength(500);
            b.Property(x => x.ProvinceCode).HasMaxLength(20);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<LotTraceLink>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "LotTraceLinks", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TokenHash).IsRequired().HasMaxLength(LotTraceLink.TokenHashLength);
            // Unique toàn cục (không kèm TenantId): tra link ẩn danh theo hash.
            b.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("UX_LotTraceLinks_TokenHash");
            b.HasIndex(x => new { x.TenantId, x.LotId }).HasDatabaseName("IX_LotTraceLinks_Tenant_Lot");
            // Mỗi lô tối đa 1 link Active (LotTraceLinkStatus.Active = 1), bảo đảm ở cấp DB.
            b.HasIndex(x => new { x.TenantId, x.LotId }).IsUnique()
                .HasFilter("\"Status\" = 1")
                .HasDatabaseName("UX_LotTraceLinks_Tenant_Lot_Active");
        });

        builder.Entity<Lot>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "Lots", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.LotCode).IsRequired().HasMaxLength(50);
            b.Property(x => x.ReceivedQuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.CurrentQuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.GrowingAreaCode).HasMaxLength(50);
            b.Property(x => x.PackingHouseCode).HasMaxLength(50);
            b.Property(x => x.DestinationMarket).HasMaxLength(2);
            b.HasIndex(x => new { x.TenantId, x.LotCode }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasIndex(x => new { x.TenantId, x.GardenId });
            b.HasIndex(x => new { x.TenantId, x.SourcePurchaseOrderId })
                .IsUnique()
                .HasFilter("\"SourcePurchaseOrderId\" IS NOT NULL");
        });

        builder.Entity<InventoryLot>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "InventoryLots", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.OnHandQuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.ReservedQuantityKg).HasColumnType("numeric(18,3)");
            b.Ignore(x => x.AvailableQuantityKg); // computed, not stored
            b.HasIndex(x => new { x.TenantId, x.WarehouseId, x.LotId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.ProductId });
        });
    }

    // ──────────────────────────────────────────────
    // FINANCE
    // ──────────────────────────────────────────────
    private static void ConfigureFinance(this ModelBuilder builder)
    {
        builder.Entity<LossAdjustmentOrder>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "LossAdjustmentOrders", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.AdjustmentNo).IsRequired().HasMaxLength(50);
            b.Property(x => x.LossQuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.LossAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.ReasonCode).HasMaxLength(50);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.LotId });
        });

        builder.Entity<FarmerDebtLedger>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerDebtLedgers", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.RunningBalance).HasColumnType("numeric(18,2)");
            b.Property(x => x.ReferenceNo).HasMaxLength(100);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.TransactionDate });
            // W-17: dòng sổ gần nhất của nông dân (CreationTime desc, Id desc) cho GetBalancesAsync và FarmerDebtLedgerManager.
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.CreationTime, x.Id })
                .IsDescending(false, false, true, true)
                .HasDatabaseName("IX_FarmerDebtLedgers_Farmer_Latest");
            b.HasIndex(x => new { x.TenantId, x.SourceWeighingTicketId })
                .HasDatabaseName("IX_FarmerDebtLedgers_SourceWeighingTicketId");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.LedgerType, x.ReferenceNo })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerDebtLedgers_Ref");
        });

        builder.Entity<FarmerPayment>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerPayments", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaymentMethod).HasConversion<int>();
            b.Property(x => x.BankReference).HasMaxLength(FarmerPayment.MaxBankReferenceLength);
            b.Property(x => x.Note).HasMaxLength(FarmerPayment.MaxNoteLength);
            b.Property(x => x.ClientRequestId).HasMaxLength(64);
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerPayments_ClientRequestId");
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
        });

        builder.Entity<FarmerBankAccount>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerBankAccounts", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.BankBin).IsRequired().HasMaxLength(6);
            b.Property(x => x.AccountNumber).IsRequired().HasMaxLength(64);
            b.Property(x => x.AccountNumberLast4).IsRequired().HasMaxLength(4);
            b.Property(x => x.AccountHolderName).IsRequired().HasMaxLength(FarmerBankAccount.MaxAccountHolderNameLength);
            b.HasIndex(x => new { x.TenantId, x.FarmerId });
            b.HasIndex(x => new { x.TenantId, x.FarmerId })
                .IsUnique()
                .HasFilter("\"IsDefault\" = true AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerBankAccounts_Default");
        });

        builder.Entity<FarmerPaymentIntent>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "FarmerPaymentIntents", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaidAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaymentRef).IsRequired().HasMaxLength(FarmerPaymentIntent.MaxPaymentRefLength);
            b.Property(x => x.Status).HasConversion<int>();
            b.Property(x => x.AccountSnapshotJson).IsRequired().HasMaxLength(FarmerPaymentIntent.MaxAccountSnapshotLength);
            b.Property(x => x.BankReference).HasMaxLength(FarmerPaymentIntent.MaxBankReferenceLength);
            b.Property(x => x.ClientRequestId).IsRequired().HasMaxLength(FarmerPaymentIntent.MaxClientRequestIdLength);
            b.HasIndex(x => new { x.TenantId, x.PaymentRef })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerPaymentIntents_PaymentRef");
            b.HasIndex(x => new { x.TenantId, x.ClientRequestId })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerPaymentIntents_ClientRequestId");
            b.HasIndex(x => x.FarmerPaymentId)
                .IsUnique()
                .HasFilter("\"FarmerPaymentId\" IS NOT NULL AND \"IsDeleted\" = false")
                .HasDatabaseName("UX_FarmerPaymentIntents_FarmerPaymentId");
            b.HasIndex(x => new { x.TenantId, x.FarmerId, x.Status });
        });
    }

    // ──────────────────────────────────────────────
    // SALES
    // ──────────────────────────────────────────────
    private static void ConfigureSales(this ModelBuilder builder)
    {
        builder.Entity<SalesOrder>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "SalesOrders", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.OrderNo).IsRequired().HasMaxLength(50);
            b.Property(x => x.TotalAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.DiscountAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.VatAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.NetAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaidAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.DebtAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.PaymentMethod).HasDefaultValue(SalesPaymentMethod.Cash);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.StockIssuedAt);
            b.HasIndex(x => new { x.TenantId, x.OrderNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.CustomerId });
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasMany(x => x.Details).WithOne().HasForeignKey(x => x.SalesOrderId).IsRequired();
        });

        builder.Entity<SalesOrderDetail>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "SalesOrderDetails", ArilyConsts.DbSchema);
            b.HasKey(x => x.Id);
            b.Property(x => x.QuantityKg).HasColumnType("numeric(18,3)");
            b.Property(x => x.UnitPrice).HasColumnType("numeric(18,2)");
            b.Property(x => x.VatRate).HasColumnType("numeric(5,2)");
            b.Property(x => x.LineAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.DiscountAllocated).HasColumnType("numeric(18,2)");
            b.Property(x => x.VatAmount).HasColumnType("numeric(18,2)");
            b.HasIndex(x => new { x.TenantId, x.SalesOrderId });
        });

        builder.Entity<EInvoice>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "EInvoices", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.IdempotencyKey).IsRequired().HasMaxLength(EInvoice.IdempotencyKeyMaxLength);
            b.Property(x => x.Provider).IsRequired().HasMaxLength(EInvoice.ProviderMaxLength);
            b.Property(x => x.ProviderInvoiceId).HasMaxLength(EInvoice.ProviderInvoiceIdMaxLength);
            b.Property(x => x.InvoiceSeries).HasMaxLength(EInvoice.InvoiceSeriesMaxLength);
            b.Property(x => x.InvoiceNo).HasMaxLength(EInvoice.InvoiceNoMaxLength);
            b.Property(x => x.LookupCode).HasMaxLength(EInvoice.LookupCodeMaxLength);
            b.Property(x => x.LastError).HasMaxLength(EInvoice.LastErrorMaxLength);
            b.Property(x => x.BuyerTaxCode).HasMaxLength(EInvoice.BuyerTaxCodeMaxLength);
            b.Property(x => x.BuyerLegalName).HasMaxLength(Customer.LegalNameMaxLength);
            b.Property(x => x.BuyerName).IsRequired().HasMaxLength(EInvoice.BuyerNameMaxLength);
            b.Property(x => x.CancelReason).HasMaxLength(EInvoice.CancelReasonMaxLength);
            b.Property(x => x.TotalAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.DiscountAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.VatAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.NetAmount).HasColumnType("numeric(18,2)");
            // Mỗi đơn 1 hoá đơn chưa huỷ; hoá đơn đã huỷ hoặc xoá mềm không chiếm chỗ.
            b.HasIndex(x => new { x.TenantId, x.SalesOrderId })
                .IsUnique()
                .HasDatabaseName("UX_EInvoices_SalesOrder_Active")
                .HasFilter("\"IsDeleted\" = false AND \"Status\" <> 4");
            // Khoá provider unique theo tenant, tính cả bản ghi đã huỷ hoặc xoá mềm (generation tăng dần nên không trùng).
            b.HasIndex(x => new { x.TenantId, x.IdempotencyKey })
                .IsUnique()
                .HasDatabaseName("UX_EInvoices_IdempotencyKey");
            b.HasIndex(x => new { x.TenantId, x.Status });
            b.HasIndex(x => new { x.TenantId, x.Status, x.NextRetryAt });
        });

        builder.Entity<CustomerDebtLedger>(b =>
        {
            b.ToTable(ArilyConsts.DbTablePrefix + "CustomerDebtLedgers", ArilyConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasColumnType("numeric(18,2)");
            b.Property(x => x.RunningBalance).HasColumnType("numeric(18,2)");
            b.Property(x => x.ReferenceNo).HasMaxLength(100);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.CustomerId });
            b.HasIndex(x => new { x.TenantId, x.TransactionDate });
        });
    }
}
