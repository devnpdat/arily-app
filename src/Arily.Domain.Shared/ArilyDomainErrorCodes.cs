namespace Arily;

public static class ArilyDomainErrorCodes
{
    /* You can add your business exception error codes here, as constants */

    public const string WeighingGrossMustBePositive = "Arily:Weighing:GrossMustBePositive";
    public const string WeighingTareMustNotBeNegative = "Arily:Weighing:TareMustNotBeNegative";
    public const string WeighingTareMustBeLessThanGross = "Arily:Weighing:TareMustBeLessThanGross";
    public const string WeighingGrossTooLarge = "Arily:Weighing:GrossTooLarge";
    public const string WeightTooPrecise = "Arily:Weight:TooPrecise";
    public const string PurchaseAdvanceAmountMustNotBeNegative = "Arily:PurchaseAdvance:AmountMustNotBeNegative";
    public const string LossAdjustmentAmountMustNotBeNegative = "Arily:LossAdjustment:AmountMustNotBeNegative";
    public const string LossAdjustmentReasonCodeInvalid = "Arily:LossAdjustment:ReasonCodeInvalid";
    public const string DebtLedgerAmountMustBePositive = "Arily:DebtLedger:AmountMustBePositive";
    public const string DebtLedgerBusy = "Arily:DebtLedger:Busy";
    public const string DocumentNumberBusy = "Arily:DocumentNumber:Busy";
    public const string FarmerPaymentAmountMustBePositive = "Arily:FarmerPayment:AmountMustBePositive";
    public const string FarmerPaymentBankReferenceTooLong = "Arily:FarmerPayment:BankReferenceTooLong";
    public const string FarmerPaymentOrderNotFound = "Arily:FarmerPayment:OrderNotFound";
    public const string FarmerPaymentOrderFarmerMismatch = "Arily:FarmerPayment:OrderFarmerMismatch";
    public const string FarmerPaymentNoteTooLong = "Arily:FarmerPayment:NoteTooLong";
    public const string FarmerPaymentLinkedToPaymentIntent = "Arily:FarmerPayment:LinkedToPaymentIntent";
    public const string FarmerPaymentLedgerEntryNotFound = "Arily:FarmerPayment:LedgerEntryNotFound";
    public const string FarmerPaymentClientRequestConflict = "Arily:FarmerPayment:ClientRequestConflict";
    public const string QualityPercentOutOfRange = "Arily:Quality:PercentOutOfRange";
    public const string QualityPayableMustBePositive = "Arily:Quality:PayableMustBePositive";
    public const string QualityOverThresholdNeedsConfirm = "Arily:Quality:OverThresholdNeedsConfirm";
    public const string QualityMoistureModeNotSupported = "Arily:Quality:MoistureModeNotSupported";
    public const string QualityRuleInvalid = "Arily:Quality:RuleInvalid";
    public const string QualityRuleAlreadyExists = "Arily:Quality:RuleAlreadyExists";
    public const string PurchaseOrderInvalidStatusTransition = "Arily:PurchaseOrder:InvalidStatusTransition";
    public const string PurchaseOrderCancelReasonRequired = "Arily:PurchaseOrder:CancelReasonRequired";
    public const string PurchaseOrderCancelReasonTooLong = "Arily:PurchaseOrder:CancelReasonTooLong";
    public const string PurchaseOrderHasDocuments = "Arily:PurchaseOrder:HasDocuments";
    public const string PurchaseOrderNotOpenForDocuments = "Arily:PurchaseOrder:NotOpenForDocuments";
    public const string PurchaseOrderLocked = "Arily:PurchaseOrder:Locked";
    public const string PurchaseOrderNotDraft = "Arily:PurchaseOrder:NotDraft";
    public const string PurchaseAdvanceOrderFarmerMismatch = "Arily:PurchaseAdvance:OrderFarmerMismatch";

    public const string DeductionReasonRequired = "Arily:DeductionLine:ReasonRequired";
    public const string DeductionReasonInvalid = "Arily:DeductionLine:ReasonInvalid";
    public const string DeductionOtherNoteTooShort = "Arily:DeductionLine:OtherNoteTooShort";
    public const string DeductionLineNoteTooLong = "Arily:DeductionLine:NoteTooLong";
    public const string DeductionLineQuantityInvalid = "Arily:DeductionLine:QuantityInvalid";
    public const string DeductionLineAmountInvalid = "Arily:DeductionLine:AmountInvalid";
    public const string DeductionLinePercentInvalid = "Arily:DeductionLine:PercentInvalid";
    public const string DisputeInvalidStatusTransition = "Arily:Dispute:InvalidStatusTransition";
    public const string DisputeResolutionNoteTooShort = "Arily:Dispute:ResolutionNoteTooShort";
    public const string DisputeResolutionNoteTooLong = "Arily:Dispute:ResolutionNoteTooLong";
    public const string DisputeOutcomeInvalid = "Arily:Dispute:OutcomeInvalid";
    public const string DisputeAdjustmentAmountInvalid = "Arily:Dispute:AdjustmentAmountInvalid";
    public const string DisputeReopenWindowExpired = "Arily:Dispute:ReopenWindowExpired";
    public const string DisputeReopenLimitReached = "Arily:Dispute:ReopenLimitReached";
    public const string DisputeNoteTooLong = "Arily:Dispute:NoteTooLong";
    public const string DisputeNoteRequired = "Arily:Dispute:NoteRequired";
    public const string DisputeSubjectNotFound = "Arily:Dispute:SubjectNotFound";
    public const string DisputeNumberGenerationFailed = "Arily:Dispute:NumberGenerationFailed";
    public const string DisputeClientRequestConflict = "Arily:Dispute:ClientRequestConflict";
    public const string ConsentNoCurrentPolicy = "Arily:Consent:NoCurrentPolicy";
    public const string ConsentEvidenceTooLong = "Arily:Consent:EvidenceTooLong";
    public const string ConsentNotFound = "Arily:Consent:NotFound";
    public const string ConsentInvalidGrantedAt = "Arily:Consent:InvalidGrantedAt";
    public const string ConsentEvidenceRequired = "Arily:Consent:EvidenceRequired";
    public const string ConsentLockBusy = "Arily:Consent:Busy";
    public const string PrivacyPolicyInvalid = "Arily:PrivacyPolicy:Invalid";
    public const string PrivacyPolicyNotFound = "Arily:PrivacyPolicy:NotFound";

    public const string FarmerBankAccountBinInvalid = "Arily:FarmerBankAccount:BinInvalid";
    public const string FarmerBankAccountNumberInvalid = "Arily:FarmerBankAccount:NumberInvalid";
    public const string FarmerBankAccountHolderInvalid = "Arily:FarmerBankAccount:HolderInvalid";
    public const string FarmerBankAccountInactive = "Arily:FarmerBankAccount:Inactive";
    public const string FarmerBankAccountRequired = "Arily:FarmerBankAccount:Required";
    public const string PaymentIntentAmountMustBePositive = "Arily:PaymentIntent:AmountMustBePositive";
    public const string PaymentIntentAmountExceedsDebt = "Arily:PaymentIntent:AmountExceedsDebt";
    public const string PaymentIntentInvalidStatus = "Arily:PaymentIntent:InvalidStatus";
    public const string PaymentIntentExpired = "Arily:PaymentIntent:Expired";
    public const string PaymentIntentNotConfirmed = "Arily:PaymentIntent:NotConfirmed";
    public const string PaymentIntentBankReferenceTooLong = "Arily:PaymentIntent:BankReferenceTooLong";
    public const string PaymentIntentClientRequestConflict = "Arily:PaymentIntent:ClientRequestConflict";
    public const string PaymentIntentBankAccountChangedBeforeConfirm = "Arily:PaymentIntent:BankAccountChangedBeforeConfirm";
    public const string PaymentIntentPaidAtOutOfRange = "Arily:PaymentIntent:PaidAtOutOfRange";
    public const string VietQrInvalidInput = "Arily:VietQr:InvalidInput";
    public const string FarmerLinkNoConsent = "Arily:FarmerLink:NoConsent";
    public const string FarmerLinkInvalidValidDays = "Arily:FarmerLink:InvalidValidDays";
    public const string FarmerLinkFarmerInactive = "Arily:FarmerLink:FarmerInactive";
    public const string FarmerLinkNotFound = "Arily:FarmerLink:NotFound";
    public const string NotificationNotFound = "Arily:Notification:NotFound";
    public const string NotificationSettingInvalid = "Arily:Notification:SettingInvalid";
    public const string NotificationZnsNotConfigured = "Arily:Notification:ZnsNotConfigured";
    public const string ZaloOAuthNotConfigured = "Arily:Notification:ZaloOAuthNotConfigured";
    public const string ZaloOAuthStateInvalid = "Arily:Notification:ZaloOAuthStateInvalid";
    public const string ZaloOAuthExchangeFailed = "Arily:Notification:ZaloOAuthExchangeFailed";
    public const string NotificationResendLimit ="Arily:Notification:ResendLimit";
    public const string NotificationResendNotAllowed = "Arily:Notification:ResendNotAllowed";
    public const string NotificationNoConsent = "Arily:Notification:NoConsent";
    public const string NotificationResendInProgress = "Arily:Notification:ResendInProgress";

    // P1-05: bảng giá niêm yết
    public const string PriceBoardPriceOutOfRange = "Arily:PriceBoard:PriceOutOfRange";
    public const string PriceBoardLargeChangeNeedsConfirm = "Arily:PriceBoard:LargeChangeNeedsConfirm";
    public const string PriceBoardProductNotFound = "Arily:PriceBoard:ProductNotFound";
    public const string PriceBoardGradeTooLong = "Arily:PriceBoard:GradeTooLong";
    public const string PriceBoardNoteTooLong = "Arily:PriceBoard:NoteTooLong";
    public const string PriceBoardSessionNoInvalid = "Arily:PriceBoard:SessionNoInvalid";
    public const string PriceBoardClientRequestConflict = "Arily:PriceBoard:ClientRequestConflict";
    public const string PriceBoardInvalidRange = "Arily:PriceBoard:InvalidRange";
    public const string PriceBoardHistoryRangeTooLong = "Arily:PriceBoard:HistoryRangeTooLong";
    public const string PriceBoardBusy = "Arily:PriceBoard:Busy";

    // P2-06: kho / lô
    public const string InventoryInsufficientStock = "Arily:Inventory:InsufficientStock";
    public const string InventoryQuantityInvalid = "Arily:Inventory:QuantityInvalid";
    public const string InventoryLotNotFound = "Arily:Inventory:LotNotFound";
    public const string InventoryBusy = "Arily:Inventory:Busy";
    public const string InventoryLotCodeConflict = "Arily:Inventory:LotCodeConflict";
    public const string InventoryLotCodeDuplicate = "Arily:Inventory:LotCodeDuplicate";
    public const string PurchaseOrderGardenMismatch = "Arily:PurchaseOrder:GardenMismatch";

    // P2-07: ranh giới vườn
    public const string GardenBoundaryTooLarge = "Arily:GardenBoundary:TooLarge";
    public const string GardenBoundaryInvalidJson = "Arily:GardenBoundary:InvalidJson";
    public const string GardenBoundaryNotPolygon = "Arily:GardenBoundary:NotPolygon";
    public const string GardenBoundaryHolesNotSupported = "Arily:GardenBoundary:HolesNotSupported";
    public const string GardenBoundaryPointCountInvalid = "Arily:GardenBoundary:PointCountInvalid";
    public const string GardenBoundaryNotClosed = "Arily:GardenBoundary:NotClosed";
    public const string GardenBoundaryCoordinateOutOfRange = "Arily:GardenBoundary:CoordinateOutOfRange";
    public const string GardenBoundaryAreaOutOfRange = "Arily:GardenBoundary:AreaOutOfRange";
    public const string GardenBoundarySelfIntersecting = "Arily:GardenBoundary:SelfIntersecting";

    // P1-10: cân
    public const string ScaleNotFound = "Arily:Scale:NotFound";
    public const string ScaleInactive = "Arily:Scale:Inactive";
    public const string ScaleOverCapacity = "Arily:Scale:OverCapacity";
    public const string ScaleCodeInvalid = "Arily:Scale:CodeInvalid";
    public const string ScaleCodeAlreadyExists = "Arily:Scale:CodeAlreadyExists";
    public const string ScaleNameInvalid = "Arily:Scale:NameInvalid";
    public const string ScaleTextTooLong = "Arily:Scale:TextTooLong";
    public const string ScaleCapacityMustBePositive = "Arily:Scale:CapacityMustBePositive";
    public const string ScaleDivisionMustBePositive = "Arily:Scale:DivisionMustBePositive";
    public const string ScaleVerificationDatesInvalid = "Arily:Scale:VerificationDatesInvalid";

    // P2-05: đơn bán hàng theo dòng chi tiết, MST khách hàng
    public const string SalesOrderNotDraft = "Arily:SalesOrder:NotDraft";
    public const string SalesOrderNoDetails = "Arily:SalesOrder:NoDetails";
    public const string SalesOrderDiscountInvalid = "Arily:SalesOrder:DiscountInvalid";
    public const string SalesOrderDetailQuantityInvalid = "Arily:SalesOrder:DetailQuantityInvalid";
    public const string SalesOrderDetailUnitPriceInvalid = "Arily:SalesOrder:DetailUnitPriceInvalid";
    public const string SalesOrderVatRateInvalid = "Arily:SalesOrder:VatRateInvalid";
    public const string SalesOrderNetBelowPaid = "Arily:SalesOrder:NetBelowPaid";
    public const string SalesOrderCustomerNotFound = "Arily:SalesOrder:CustomerNotFound";
    public const string SalesOrderProductNotFound = "Arily:SalesOrder:ProductNotFound";
    public const string SalesOrderLotNotFound = "Arily:SalesOrder:LotNotFound";
    public const string SalesOrderLotProductMismatch = "Arily:SalesOrder:LotProductMismatch";
    public const string SalesOrderPaidAmountInvalid = "Arily:SalesOrder:PaidAmountInvalid";
    public const string SalesOrderProductInactive = "Arily:SalesOrder:ProductInactive";
    public const string SalesOrderLotNotSellable = "Arily:SalesOrder:LotNotSellable";
    public const string CustomerTaxCodeInvalid = "Arily:Customer:TaxCodeInvalid";
    public const string LotTraceLotNotFound = "Arily:LotTrace:LotNotFound";
    public const string LotTraceLinkNotFound = "Arily:LotTrace:LinkNotFound";
    public const string LotTraceLinkConflict = "Arily:LotTrace:LinkConflict";
    public const string EInvoiceOrderStatusInvalid = "Arily:EInvoice:OrderStatusInvalid";
    public const string EInvoiceProviderNotConfigured = "Arily:EInvoice:ProviderNotConfigured";
    public const string EInvoiceBusy = "Arily:EInvoice:Busy";
    public const string EInvoiceNotIssued = "Arily:EInvoice:NotIssued";
    public const string EInvoiceStatusInvalid = "Arily:EInvoice:StatusInvalid";
    public const string EInvoiceRetryExhausted = "Arily:EInvoice:RetryExhausted";
    public const string EInvoiceCancelReasonRequired = "Arily:EInvoice:CancelReasonRequired";
    public const string EInvoiceProviderError = "Arily:EInvoice:ProviderError";
    public const string EInvoiceTotalMismatch = "Arily:EInvoice:TotalMismatch";
    public const string EInvoiceSellerInfoMissing = "Arily:EInvoice:SellerInfoMissing";
    public const string EInvoiceSellerTaxCodeInvalid = "Arily:EInvoice:SellerTaxCodeInvalid";
    public const string SalesOrderHasEInvoice = "Arily:SalesOrder:HasEInvoice";

    // P3-02: hồ sơ vùng trồng, chứng nhận vườn, hồ sơ xuất khẩu của lô
    public const string GrowingAreaCodeInvalid = "Arily:GrowingArea:CodeInvalid";
    public const string PackingHouseCodeInvalid = "Arily:Lot:PackingHouseCodeInvalid";
    public const string LotDestinationMarketInvalid = "Arily:Lot:DestinationMarketInvalid";
    public const string GardenCertificationGardenNotFound = "Arily:GardenCertification:GardenNotFound";
    public const string GardenCertificationNotFound = "Arily:GardenCertification:NotFound";
    public const string GardenCertificationTypeInvalid = "Arily:GardenCertification:TypeInvalid";
    public const string GardenCertificationNumberInvalid = "Arily:GardenCertification:NumberInvalid";
    public const string GardenCertificationIssuedByTooLong = "Arily:GardenCertification:IssuedByTooLong";
    public const string GardenCertificationDatesInvalid = "Arily:GardenCertification:DatesInvalid";
    public const string GardenCertificationDuplicate = "Arily:GardenCertification:Duplicate";
    public const string GardenCertificationWithinDaysInvalid = "Arily:GardenCertification:WithinDaysInvalid";
    public const string SalesOrderAlreadyDelivered = "Arily:SalesOrder:AlreadyDelivered";

    // P3-08: kết quả kiểm nghiệm của lô
    public const string LotLabTestNotFound = "Arily:LotLabTest:NotFound";
    public const string LotLabTestResultRequired = "Arily:LotLabTest:ResultRequired";
    public const string LotLabTestValueInvalid = "Arily:LotLabTest:ValueInvalid";
    public const string LotLabTestSampledDateInFuture = "Arily:LotLabTest:SampledDateInFuture";
    public const string LotLabTestDuplicate = "Arily:LotLabTest:Duplicate";
    public const string LotLabTestFieldInvalid = "Arily:LotLabTest:FieldInvalid";
    // P3-03b: mã HS của sản phẩm
    public const string ProductInvalidHsCode = "Arily:Product:InvalidHsCode";
    // P2-03: sổ doanh thu hộ kinh doanh
    public const string BusinessExpenseNotFound = "Arily:BusinessExpense:NotFound";
    public const string BusinessExpenseAmountInvalid = "Arily:BusinessExpense:AmountInvalid";
    public const string BusinessExpenseDateInvalid = "Arily:BusinessExpense:DateInvalid";
    public const string BusinessExpenseCategoryInvalid = "Arily:BusinessExpense:CategoryInvalid";
    public const string BusinessExpenseNoteTooLong = "Arily:BusinessExpense:NoteTooLong";
    public const string BusinessExpenseReferenceNoTooLong = "Arily:BusinessExpense:ReferenceNoTooLong";
    public const string BusinessLedgerRangeInvalid = "Arily:BusinessLedger:RangeInvalid";
    public const string BusinessLedgerTooManyRows = "Arily:BusinessLedger:TooManyRows";

    // P3-04: giá hẹn
    public const string PriceCommitmentNotFound = "Arily:PriceCommitment:NotFound";
    public const string PriceCommitmentNotDraft = "Arily:PriceCommitment:NotDraft";
    public const string PriceCommitmentPriceInvalid = "Arily:PriceCommitment:PriceInvalid";
    public const string PriceCommitmentDatesInvalid = "Arily:PriceCommitment:DatesInvalid";
    public const string PriceCommitmentFieldInvalid = "Arily:PriceCommitment:FieldInvalid";
    public const string PriceCommitmentGardenMismatch = "Arily:PriceCommitment:GardenMismatch";
    public const string PriceCommitmentInvalidTransition = "Arily:PriceCommitment:InvalidTransition";
    public const string PriceCommitmentCancelReasonRequired = "Arily:PriceCommitment:CancelReasonRequired";
    public const string PriceCommitmentExpired = "Arily:PriceCommitment:Expired";
    public const string PriceCommitmentNumberGenerationFailed = "Arily:PriceCommitment:NumberGenerationFailed";
    public const string PriceCommitmentFarmerNotFound = "Arily:PriceCommitment:FarmerNotFound";
    public const string PriceCommitmentProductNotFound = "Arily:PriceCommitment:ProductNotFound";
    public const string DeforestationEvidenceRequired = "Arily:Deforestation:EvidenceRequired";
    public const string DeforestationEvidenceTooLong = "Arily:Deforestation:EvidenceTooLong";
    public const string DeforestationDeclaredAtInvalid = "Arily:Deforestation:DeclaredAtInvalid";
    public const string DeforestationSourceInvalid = "Arily:Deforestation:SourceInvalid";

    // Dự báo thu hoạch (P3-06)
    public const string HarvestForecastDatesInvalid = "Arily:HarvestForecast:DatesInvalid";
    public const string HarvestForecastSpanTooLong = "Arily:HarvestForecast:SpanTooLong";
    public const string HarvestForecastDateOutOfRange = "Arily:HarvestForecast:DateOutOfRange";
    public const string HarvestForecastKgInvalid = "Arily:HarvestForecast:KgInvalid";
    public const string HarvestForecastFieldInvalid = "Arily:HarvestForecast:FieldInvalid";
    public const string HarvestForecastInvalidTransition = "Arily:HarvestForecast:InvalidTransition";
    public const string HarvestForecastFarmerNotFound = "Arily:HarvestForecast:FarmerNotFound";
    public const string HarvestForecastProductNotFound = "Arily:HarvestForecast:ProductNotFound";
    public const string HarvestForecastGardenMismatch = "Arily:HarvestForecast:GardenMismatch";
    public const string HarvestForecastTooManyActive = "Arily:HarvestForecast:TooManyActive";
    public const string HarvestForecastNotFound = "Arily:HarvestForecast:NotFound";
    public const string HarvestForecastCalendarRangeInvalid = "Arily:HarvestForecast:CalendarRangeInvalid";

    // Đồng bộ offline (P2-01)
    public const string SyncBatchEmpty = "Arily:Sync:BatchEmpty";
    public const string SyncBatchTooLarge = "Arily:Sync:BatchTooLarge";
    public const string SyncClientRequestIdRequired = "Arily:Sync:ClientRequestIdRequired";
    public const string SyncItemTypeInvalid = "Arily:Sync:ItemTypeInvalid";
    public const string SyncPayloadInvalid = "Arily:Sync:PayloadInvalid";
    public const string SyncPullTakeInvalid = "Arily:Sync:PullTakeInvalid";
    public const string SyncNotAllowed = "Arily:Sync:NotAllowed";
    public const string SyncItemFailed = "Arily:Sync:ItemFailed";
    public const string SyncClientRequestConflict = "Arily:Sync:ClientRequestConflict";
    // Bảng kê thu mua không hoá đơn (P2-02)
    public const string PurchaseStatementNotFound = "Arily:PurchaseStatement:NotFound";
    public const string PurchaseStatementLocked = "Arily:PurchaseStatement:Locked";
    public const string PurchaseStatementRangeInvalid = "Arily:PurchaseStatement:RangeInvalid";
    public const string PurchaseStatementFieldInvalid = "Arily:PurchaseStatement:FieldInvalid";
    public const string PurchaseStatementNoOrders = "Arily:PurchaseStatement:NoOrders";
    public const string PurchaseStatementTooManyLines = "Arily:PurchaseStatement:TooManyLines";
    public const string PurchaseStatementOrderAlreadyLocked = "Arily:PurchaseStatement:OrderAlreadyLocked";
    public const string PurchaseStatementNumberGenerationFailed = "Arily:PurchaseStatement:NumberGenerationFailed";
    public const string FarmingDiaryFarmerNotFound = "Arily:FarmingDiary:FarmerNotFound";
    public const string FarmingDiaryGardenMismatch = "Arily:FarmingDiary:GardenMismatch";
    public const string FarmingDiaryDateInvalid = "Arily:FarmingDiary:DateInvalid";
    public const string FarmingDiaryFieldInvalid = "Arily:FarmingDiary:FieldInvalid";
    public const string FarmingDiaryTooManyPerDay = "Arily:FarmingDiary:TooManyPerDay";
    public const string FarmingDiaryTooManyFiles = "Arily:FarmingDiary:TooManyFiles";
    public const string FarmingDiaryFileTooLarge = "Arily:FarmingDiary:FileTooLarge";
    public const string FarmingDiaryFileInvalid = "Arily:FarmingDiary:FileInvalid";
    public const string FarmingDiaryNotFound = "Arily:FarmingDiary:NotFound";
    public const string FarmingDiaryRangeInvalid = "Arily:FarmingDiary:RangeInvalid";
    public const string PaymentBankAccountChanged = "Arily:Payment:BankAccountChanged";

    // Quyền của chủ thể dữ liệu (P2-08)
    public const string DataSubjectConfirmCodeMismatch = "Arily:DataSubject:ConfirmCodeMismatch";
    public const string DataSubjectAlreadyAnonymized = "Arily:DataSubject:AlreadyAnonymized";
    public const string DataSubjectReasonRequired = "Arily:DataSubject:ReasonRequired";
    public const string FarmerAnonymizedCannotUpdate = "Arily:Farmer:AnonymizedCannotUpdate";

    // P3-07: bản sao sổ giao dịch nông dân tự xuất
    public const string CreditStatementNotFound = "Arily:CreditStatement:NotFound";
    public const string CreditStatementPeriodInvalid = "Arily:CreditStatement:PeriodInvalid";
    public const string CreditStatementTooManyPerDay = "Arily:CreditStatement:TooManyPerDay";
    public const string CreditStatementConsentRequired = "Arily:CreditStatement:ConsentRequired";
    public const string CreditStatementAlreadyRevoked = "Arily:CreditStatement:AlreadyRevoked";
    public const string CreditStatementRevokeReasonRequired = "Arily:CreditStatement:RevokeReasonRequired";
    public const string CreditStatementSigningKeyMissing = "Arily:CreditStatement:SigningKeyMissing";

    // W-15: gói cước và đăng ký tenant
    public const string PlanMaxUsersReached = "Arily:Plan:MaxUsersReached";
    public const string PlanMaxTicketsReached = "Arily:Plan:MaxTicketsReached";
    public const string PlanNotFound = "Arily:Plan:NotFound";
    public const string PlanTenantNotFound = "Arily:Plan:TenantNotFound";
    public const string PlanHostOnly = "Arily:Plan:HostOnly";
    public const string PlanExportNotAllowed = "Arily:Plan:ExportNotAllowed";
    public const string SignupFieldInvalid = "Arily:Signup:FieldInvalid";
    public const string SignupPhoneInvalid = "Arily:Signup:PhoneInvalid";
    public const string SignupEmailInvalid = "Arily:Signup:EmailInvalid";
    public const string SignupPasswordInvalid = "Arily:Signup:PasswordInvalid";
    public const string SignupAlreadyRegistered = "Arily:Signup:AlreadyRegistered";
}
