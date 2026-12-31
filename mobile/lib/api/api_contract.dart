/// MỌI đường dẫn / tên trường giao tiếp với backend gom ở đây.
/// Hợp đồng thật (backend sync đã gộp, /tmp/task_w5_contract.txt). Backend đổi thì chỉ sửa file này.
library;

class ApiContract {
  ApiContract._();

  /// Ghép baseUrl (có hoặc không có '/' cuối) với đường dẫn tương đối.
  static Uri buildUri(String baseUrl, String path, [Map<String, String>? query]) {
    final base = baseUrl.endsWith('/') ? baseUrl : '$baseUrl/';
    final uri = Uri.parse(base).resolve(path);
    return (query == null || query.isEmpty) ? uri : uri.replace(queryParameters: query);
  }

  // ---- Đường dẫn (tương đối so với baseUrl) ----
  static const String tokenPath = 'connect/token';
  static const String pushPath = 'api/app/sync/push';
  static const String pullPath = 'api/app/sync/pull';

  /// GET api/app/weighing-tickets/{serverId}/receipt?width=58|80&charset=Unicode|NoDiacritics
  static String receiptPath(String serverId) => 'api/app/weighing-tickets/$serverId/receipt';
  /// Khoá chứa bytes ESC/POS (base64) trong WeighingTicketReceiptDto.
  static const String receiptBase64Key = 'escPosBase64';
  static const String receiptWidthParam = 'width';
  static const String receiptCharsetParam = 'charset';
  static const String charsetUnicode = 'Unicode';
  static const String charsetNoDiacritics = 'NoDiacritics';

  static const int maxPushBatch = 200;
  static const int pullTake = 500;

  // ---- Đăng nhập: client công khai, KHÔNG có client_secret ----
  static const String clientId = 'Arily_Mobile';
  static const String scope = 'openid offline_access Arily';
  static const String grantPassword = 'password';
  static const String grantRefresh = 'refresh_token';
  static const String tokenAccessTokenKey = 'access_token';
  static const String tokenRefreshTokenKey = 'refresh_token';

  // ---- Push ----
  static const String typeWeighingTicket = 'WeighingTicket';
  static const String typePurchaseAdvance = 'PurchaseAdvance';
  static const String typeFarmerPayment = 'FarmerPayment';
  static const String typeFarmer = 'Farmer';

  /// Payload Farmer (CreateUpdateFarmerDto). Code để trống: server tự sinh.
  static const String fmFullName = 'fullName';
  static const String fmPhoneNumber = 'phoneNumber';
  static const String fmAddress = 'address';
  static const String fmNote = 'note';
  static const String fmStatus = 'status';
  static const String fmCode = 'code';
  static const String fmNickName = 'nickName';

  /// Thông báo khi thao tác với nông dân tạo offline mà chưa đẩy lên server.
  static const String farmerNotSyncedMessage = 'Nông dân chưa đồng bộ — cần mạng';
  static const String pendingFarmerLabel = 'Chờ đồng bộ';

  /// Payload FarmerPayment (CreateFarmerPaymentDto): tiền là số nguyên đồng.
  static const String fpFarmerId = 'farmerId';
  static const String fpAmount = 'amount';
  static const String fpPaymentMethod = 'paymentMethod';
  static const String fpPaidAt = 'paidAt';
  static const String fpNote = 'note';

  /// Công nợ cache cục bộ (lưu trong sync_state, không đổi schema SQLite).
  static const String debtBalancesPath = 'api/app/farmer-debt-ledgers/balances';
  static const String debtLedgerPath = 'api/app/farmer-debt-ledgers';
  static const int debtLedgerKeep = 50;
  static const int debtBalancesTake = 200;
  static const String stateDebtBalances = 'debt:balances';
  static String stateDebtLedger(String farmerId) => 'debt:ledger:$farmerId';

  static const String pushItemsKey = 'items';
  static const String itemClientRequestIdKey = 'clientRequestId';
  static const String itemTypeKey = 'type';
  static const String itemPayloadKey = 'payload';
  static const String itemClientCreatedAtKey = 'clientCreatedAt';

  static const String resultsKey = 'results';
  static const String resultClientRequestIdKey = 'clientRequestId';
  static const String resultStatusKey = 'status';
  static const String resultServerIdKey = 'serverId';
  static const String resultErrorCodeKey = 'errorCode';
  static const String resultErrorMessageKey = 'errorMessage';

  static const String statusCreated = 'Created';
  static const String statusDuplicate = 'Duplicate';
  static const String statusRejected = 'Rejected';

  // ---- Payload WeighingTicket ----
  static const String wtPurchaseOrderId = 'purchaseOrderId';
  static const String wtTicketNo = 'ticketNo';
  static const String wtInputUnit = 'inputUnit'; // Kg|Yen|Ta|Tan
  static const String wtGrossWeightKg = 'grossWeightKg';
  static const String wtTareWeightKg = 'tareWeightKg';
  static const String wtWeighedAt = 'weighedAt'; // ISO-8601 UTC
  static const String wtImpurityPercent = 'impurityPercent';
  static const String wtMoisturePercent = 'moisturePercent';
  static const String wtConfirmOverThreshold = 'confirmOverThreshold';
  static const String wtScaleId = 'scaleId';
  static const String wtNote = 'note';
  static const String ticketNoPrefix = 'TAM-';

  // ---- Payload PurchaseAdvance ----
  static const String paPurchaseOrderId = 'purchaseOrderId';
  static const String paFarmerId = 'farmerId';
  static const String paAmount = 'amount'; // số nguyên VND
  static const String paPaymentMethod = 'paymentMethod';
  static const String paAdvancedAt = 'advancedAt';
  static const String paNote = 'note';
  static const List<String> paymentMethods = ['Cash', 'BankTransfer', 'VietQr', 'EWallet', 'Other'];

  // ---- Pull ----
  static const String pullSinceParam = 'since';
  static const String pullTakeParam = 'take';
  static const String pullServerTimeKey = 'serverTime';
  static const String pullNextSinceKey = 'nextSince';
  static const String pullHasMoreKey = 'hasMore';
  static const String pullDeletedKey = 'deleted';
  static const String pullRestrictedTypesKey = 'restrictedTypes';
  static const String pullNonCashThresholdKey = 'nonCashThresholdVnd';
  static const String resultCashOverKey = 'cashOverNonCashThreshold';
  static const int defaultNonCashThresholdVnd = 5000000;
  static const String stateNonCashThreshold = 'nonCashThresholdVnd';
  static const String stateCashWarnPrefix = 'cashWarn:';
  static const String deletedTypeKey = 'type';
  static const String deletedIdKey = 'id';

  /// Tên bảng cache cục bộ == tên mảng trong response pull.
  static const String tFarmers = 'farmers';
  static const String tProducts = 'products';
  static const String tUnits = 'units';
  static const String tPrices = 'prices';
  static const String tScales = 'scales';
  static const String tPurchaseOrders = 'purchaseOrders';
  static const List<String> referenceTables = [
    tFarmers,
    tProducts,
    tUnits,
    tPrices,
    tScales,
    tPurchaseOrders,
  ];

  /// `deleted[].type` -> bảng cache. Loại lạ trả null (bỏ qua).
  static String? tableForTombstoneType(String? type) {
    switch (type) {
      case 'Farmer':
        return tFarmers;
      case 'Product':
        return tProducts;
      case 'UnitOfMeasure':
        return tUnits;
      case 'Scale':
        return tScales;
      case 'PriceBoardEntry':
        return tPrices;
      case 'PurchaseOrder':
        return tPurchaseOrders;
    }
    return null;
  }

  // ---- Trường dữ liệu tham chiếu ----
  static const String idKey = 'id';
  // farmers
  static const String farmerFullName = 'fullName';
  static const String farmerMaskedPhone = 'maskedPhone';
  // chung
  static const String isActiveKey = 'isActive';
  static const String codeKey = 'code';
  static const String nameKey = 'name';
  // products
  static const String productUnitOfMeasureId = 'unitOfMeasureId';
  // prices
  static const String priceProductId = 'productId';
  static const String priceEffectiveDate = 'effectiveDate'; // yyyy-MM-dd
  static const String priceSessionNo = 'sessionNo';
  static const String priceGrade = 'grade';
  static const String priceUnitPricePerKg = 'unitPricePerKg';
  static const String priceVersion = 'version';
  static const String pricePublishedAt = 'publishedAt';
  // scales
  static const String scaleMaxCapacityKg = 'maxCapacityKg';
  static const String scaleDivisionKg = 'divisionKg';
  static const String scaleVerificationExpiresAt = 'verificationExpiresAt'; // yyyy-MM-dd | null
  // purchaseOrders
  static const String poOrderNo = 'orderNo';
  static const String poFarmerId = 'farmerId';
  static const String poProductId = 'productId';
  static const String poGardenId = 'gardenId';
  static const String poUnitPrice = 'unitPrice';
  static const String poStatus = 'status'; // Draft|Confirmed|Completed|Cancelled
  static const String poPurchaseDate = 'purchaseDate';
  static const List<String> poStatusesHiddenFromNewTicket = ['Completed', 'Cancelled'];
}
