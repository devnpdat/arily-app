import 'dart:async';
import 'dart:convert';

import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:flutter/foundation.dart';

import '../api/api_contract.dart';
import '../auth/auth_service.dart';
import '../data/debt_cache.dart';
import '../data/local_store.dart';
import '../data/models.dart';
import '../receipt/escpos_encoder.dart';
import '../receipt/receipt_builder.dart';
import '../receipt/receipt_printer.dart';
import '../sync/account_switch.dart';
import '../sync/sync_runner.dart';

class AppState extends ChangeNotifier {
  AppState({
    required this.store,
    required this.auth,
    required this.runner,
    required this.printer,
    Connectivity? connectivity,
  }) : _connectivity = connectivity ?? Connectivity();

  final LocalStore store;
  final AuthService auth;
  final SyncRunner runner;
  final ReceiptPrinter printer;
  final Connectivity _connectivity;

  /// Bản sao công nợ để xem khi mất mạng.
  late final DebtCache debtCache = DebtCache(store);

  bool online = true;
  bool syncing = false;
  String? lastSyncMessage;
  PaperWidth paper = PaperWidth.mm58;
  bool asciiOnly = false;

  List<OutboxItem> tickets = [];
  List<OutboxItem> advances = [];
  List<OutboxItem> payments = [];

  /// Nông dân tạo offline (outbox type Farmer), mọi trạng thái.
  List<OutboxItem> farmerOutbox = [];

  /// Nông dân đã tạo trên máy nhưng chưa được server ghi nhận (id tạm = clientRequestId).
  List<Farmer> get pendingFarmers => [
        for (final i in farmerOutbox)
          if (i.status != OutboxStatus.synced)
            Farmer(
              id: i.clientRequestId,
              fullName: FarmerData.fromPayload(i.payload).fullName,
              isActive: true,
            )
      ];

  /// [farmerId] là id tạm của nông dân chưa đồng bộ: chưa thể tạo tạm ứng / phiếu / khoản trả cho họ.
  bool isFarmerUnsynced(String farmerId) =>
      farmerOutbox.any((i) => i.clientRequestId == farmerId && i.status != OutboxStatus.synced);

  /// Ngưỡng cảnh báo tiền mặt (VND) lấy từ lần pull gần nhất; ≤ 0 = tắt.
  int nonCashThresholdVnd = ApiContract.defaultNonCashThresholdVnd;

  /// clientRequestId của tạm ứng mà server báo tiền mặt vượt ngưỡng.
  Set<String> cashWarnedIds = {};

  /// Có cần cảnh báo nếu lưu tạm ứng tiền mặt [amount] cho [farmerId] lúc này không.
  bool shouldWarnCash({required String farmerId, required String paymentMethod, required int amount}) =>
      shouldWarnCashAdvance(
        paymentMethod: paymentMethod,
        amount: amount,
        sameDayCashBefore: cashAdvanceTotalSameVnDay([...advances, ...payments], farmerId, DateTime.now().toUtc()),
        threshold: nonCashThresholdVnd,
      );

  List<Farmer> farmers = [];
  List<Product> products = [];
  List<Scale> scales = [];
  List<PricePoint> prices = [];
  List<PurchaseOrder> purchaseOrders = [];

  /// Đơn còn cân được (ẩn Completed/Cancelled), mới nhất trước.
  List<PurchaseOrder> get openOrders => purchaseOrders.where((o) => o.isOpenForNewTicket).toList();

  Farmer? farmerById(String id) => farmers.where((f) => f.id == id).firstOrNull;
  Product? productById(String id) => products.where((p) => p.id == id).firstOrNull;
  PurchaseOrder? orderById(String id) => purchaseOrders.where((o) => o.id == id).firstOrNull;

  StreamSubscription<ConnectivityResult>? _sub;
  Timer? _retryTimer;

  bool get loggedIn => auth.isLoggedIn;

  Future<void> init() async {
    await reload();
    final first = await _connectivity.checkConnectivity();
    online = _isOnline(first);
    _sub = _connectivity.onConnectivityChanged.listen((r) {
      final was = online;
      online = _isOnline(r);
      notifyListeners();
      if (online && !was) syncNow();
    });
    if (online && loggedIn) unawaited(syncNow());
  }

  bool _isOnline(ConnectivityResult r) => r != ConnectivityResult.none;

  Future<void> reload() async {
    final all = await store.listOutbox();
    tickets = all.where((i) => i.type == ApiContract.typeWeighingTicket).toList();
    advances = all.where((i) => i.type == ApiContract.typePurchaseAdvance).toList();
    payments = all.where((i) => i.type == ApiContract.typeFarmerPayment).toList();
    farmerOutbox = all.where((i) => i.type == ApiContract.typeFarmer).toList();
    nonCashThresholdVnd = int.tryParse(await store.getState(ApiContract.stateNonCashThreshold) ?? '') ??
        ApiContract.defaultNonCashThresholdVnd;
    cashWarnedIds = {
      for (final a in [...advances, ...payments])
        if (a.status == OutboxStatus.synced &&
            await store.getState('${ApiContract.stateCashWarnPrefix}${a.clientRequestId}') == '1')
          a.clientRequestId,
    };
    farmers = (await store.listReference(ApiContract.tFarmers)).map(Farmer.fromJson).toList()
      ..sort((a, b) => a.fullName.compareTo(b.fullName));
    products = (await store.listReference(ApiContract.tProducts)).map(Product.fromJson).toList()
      ..sort((a, b) => a.name.compareTo(b.name));
    scales = (await store.listReference(ApiContract.tScales)).map(Scale.fromJson).where((s) => s.isActive).toList();
    prices = (await store.listReference(ApiContract.tPrices)).map(PricePoint.fromJson).toList();
    purchaseOrders = (await store.listReference(ApiContract.tPurchaseOrders)).map(PurchaseOrder.fromJson).toList()
      ..sort((a, b) => (b.purchaseDate ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true))
          .compareTo(a.purchaseDate ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true)));
    notifyListeners();
  }

  Future<void> login(String baseUrl, String user, String password) async {
    // Đổi tài khoản / máy chủ: chặn nếu còn phiếu chưa gửi, không thì xoá cache cũ (W-18 #1).
    final guard = AccountSwitchGuard(store, auth);
    final switched = await guard.check(user, baseUrl);
    await auth.login(baseUrl: baseUrl, userName: user, password: password);
    if (switched) {
      await guard.clearCache();
      await reload();
    }
    await auth.setOutboxOwner(user, baseUrl);
    notifyListeners();
    unawaited(syncNow());
  }

  Future<void> logout() async {
    await auth.logout();
    notifyListeners();
  }

  /// Đơn giá theo kg của đơn mua; null = chưa chốt giá.
  double? orderPricePerKg(String purchaseOrderId) => orderById(purchaseOrderId)?.pricePerKgOrNull;

  /// Tạo phiếu: chỉ ghi vào outbox cục bộ, không cần mạng.
  /// clientRequestId (32 hex) sinh 1 lần ở đây; ticketNo tạm "TAM-xxxxxxxx" lấy từ nó.
  Future<OutboxItem> createTicket({
    required String purchaseOrderId,
    required WeightUnit unit,
    required double grossInUnit,
    required double tareInUnit,
    double impurityPercent = 0,
    double moisturePercent = 0,
    String? scaleId,
    String? note,
  }) async {
    final id = newClientRequestId();
    final now = DateTime.now().toUtc();
    final data = WeighingTicketData.fromInput(
      purchaseOrderId: purchaseOrderId,
      ticketNo: generateTicketNo(id),
      unit: unit,
      grossInUnit: grossInUnit,
      tareInUnit: tareInUnit,
      weighedAt: now,
      impurityPercent: impurityPercent,
      moisturePercent: moisturePercent,
      scaleId: scaleId,
      note: note,
    );
    final item = OutboxItem(
      clientRequestId: id,
      type: ApiContract.typeWeighingTicket,
      payloadJson: _encode(data.toPayload()),
      createdAt: now,
    );
    await store.insertOutbox(item);
    await reload();
    if (online && loggedIn) unawaited(syncNow());
    return item;
  }

  /// Tạo tạm ứng: ghi vào outbox cục bộ (cùng hàng đợi push với phiếu cân), không cần mạng.
  /// farmerId lấy từ đơn mua. Ném [ArgumentError] nếu đơn không có hoặc số tiền sai.
  Future<OutboxItem> createAdvance({
    required String purchaseOrderId,
    required int amount,
    String paymentMethod = 'Cash',
    String? note,
  }) async {
    final order = orderById(purchaseOrderId);
    if (order == null) throw ArgumentError('Không tìm thấy đơn mua');
    if (isFarmerUnsynced(order.farmerId)) throw ArgumentError(ApiContract.farmerNotSyncedMessage);
    if (amount <= 0) throw ArgumentError('Số tiền phải lớn hơn 0');
    final trimmed = note?.trim();
    final item = buildAdvanceOutboxItem(PurchaseAdvanceData(
      purchaseOrderId: purchaseOrderId,
      farmerId: order.farmerId,
      amount: amount,
      paymentMethod: paymentMethod,
      advancedAt: DateTime.now().toUtc(),
      note: (trimmed == null || trimmed.isEmpty) ? null : trimmed,
    ));
    await store.insertOutbox(item);
    await reload();
    if (online && loggedIn) unawaited(syncNow());
    return item;
  }

  /// Trả tiền nông dân: ghi vào outbox cục bộ (idempotent theo clientRequestId), không cần mạng.
  /// Ném [ArgumentError] nếu số tiền sai.
  Future<OutboxItem> createFarmerPayment({
    required String farmerId,
    required int amount,
    String paymentMethod = 'Cash',
    String? note,
  }) async {
    if (isFarmerUnsynced(farmerId)) throw ArgumentError(ApiContract.farmerNotSyncedMessage);
    if (amount <= 0) throw ArgumentError('Số tiền phải lớn hơn 0');
    final trimmed = note?.trim();
    final item = buildPaymentOutboxItem(FarmerPaymentData(
      farmerId: farmerId,
      amount: amount,
      paymentMethod: paymentMethod,
      paidAt: DateTime.now().toUtc(),
      note: (trimmed == null || trimmed.isEmpty) ? null : trimmed,
    ));
    await store.insertOutbox(item);
    await reload();
    if (online && loggedIn) unawaited(syncNow());
    return item;
  }

  /// Tạo nông dân khi offline: ghi vào outbox (idempotent theo clientRequestId), không cần mạng.
  Future<OutboxItem> createFarmer({
    required String fullName,
    required String phoneNumber,
    String? address,
    String? note,
    String? nickName,
    String code = '',
  }) async {
    final name = fullName.trim();
    final phone = phoneNumber.trim();
    if (name.isEmpty) throw ArgumentError('Nhập họ và tên');
    if (phone.isEmpty) throw ArgumentError('Nhập số điện thoại');
    String? clean(String? s) => (s == null || s.trim().isEmpty) ? null : s.trim();
    final item = buildFarmerOutboxItem(
        FarmerData(
            fullName: name,
            phoneNumber: phone,
            address: clean(address),
            note: clean(note),
            nickName: clean(nickName),
            code: code.trim()));
    await store.insertOutbox(item);
    await reload();
    if (online && loggedIn) unawaited(syncNow());
    return item;
  }

  /// Phiếu chưa đồng bộ (tạm ứng, khoản trả) đang dùng id tạm [farmerTempId] của nông dân tạo offline.
  List<OutboxItem> dependentsOfFarmer(String farmerTempId) => [
        for (final a in advances)
          if (a.status != OutboxStatus.synced && PurchaseAdvanceData.fromPayload(a.payload).farmerId == farmerTempId)
            a,
        for (final p in payments)
          if (p.status != OutboxStatus.synced && FarmerPaymentData.fromPayload(p.payload).farmerId == farmerTempId)
            p,
      ];

  /// Đưa bản ghi bị từ chối về Pending rồi đồng bộ lại (W-18 #3). Trả false nếu bản ghi không còn ở Rejected.
  Future<bool> resendRejected(String clientRequestId) async {
    final ok = await store.resendRejected(clientRequestId);
    await reload();
    if (ok && online && loggedIn) unawaited(syncNow());
    return ok;
  }

  /// Bỏ bản ghi bị từ chối khỏi outbox (W-18 #3). Nông dân tạo offline còn phiếu khác dùng id tạm của họ
  /// thì không cho bỏ: ném [ArgumentError] kèm lý do. Trả false nếu bản ghi không còn ở Rejected.
  Future<bool> discardRejected(String clientRequestId) async {
    final item = await store.getOutbox(clientRequestId);
    if (item != null && item.type == ApiContract.typeFarmer) {
      final deps = dependentsOfFarmer(clientRequestId);
      if (deps.isNotEmpty) {
        throw ArgumentError('Còn ${deps.length} phiếu tạm ứng / trả tiền chưa gửi của nông dân này. '
            'Bỏ các phiếu đó trước rồi mới bỏ nông dân.');
      }
    }
    final ok = await store.deleteRejected(clientRequestId);
    await reload();
    return ok;
  }

  /// Khoản trả đang chờ gửi / bị từ chối của một nông dân (hiển thị trên màn công nợ).
  List<OutboxItem> unsyncedPaymentsOf(String farmerId) => [
        for (final p in payments)
          if (p.status != OutboxStatus.synced && FarmerPaymentData.fromPayload(p.payload).farmerId == farmerId) p
      ];

  String _encode(Map<String, dynamic> m) => jsonEncode(m);

  ReceiptInput receiptInputFor(OutboxItem item) {
    final data = WeighingTicketData.fromPayload(item.payload);
    final order = orderById(data.purchaseOrderId);
    final farmer = order == null ? null : farmerById(order.farmerId);
    final product = order == null ? null : productById(order.productId);
    final scale = scales.where((s) => s.id == data.scaleId).firstOrNull;
    return ReceiptInput(
      clientRequestId: item.clientRequestId,
      ticket: data,
      farmerName: farmer?.fullName ?? '(không rõ)',
      farmerPhone: farmer?.maskedPhone,
      productName: product?.name ?? '(không rõ)',
      unitPricePerKg: order?.pricePerKgOrNull,
      scaleCode: scale?.code,
      scaleInspectionExpiresAt: scale?.verificationExpiresAt,
      // Số phiếu chính thức chỉ có trên server; phiếu cục bộ in số TAM-.
      serverTicketNo: null,
    );
  }

  List<ReceiptLine> receiptLines(OutboxItem item) => buildReceipt(receiptInputFor(item), paper);

  /// In phiếu. Đã đồng bộ (có serverId) và có mạng: lấy bytes ESC/POS từ server;
  /// không lấy được thì dựng phiếu trên máy.
  Future<void> printTicket(OutboxItem item) async {
    Uint8List? bytes;
    if (item.status == OutboxStatus.synced && item.serverId != null && online) {
      bytes = await runner.client.fetchReceipt(item.serverId!, width: paper.mm, noDiacritics: asciiOnly);
    }
    bytes ??= EscPosEncoder.encode(receiptLines(item), asciiOnly: asciiOnly);
    await printer.printBytes(bytes);
  }

  void setPaper(PaperWidth p) {
    paper = p;
    notifyListeners();
  }

  void setAsciiOnly(bool v) {
    asciiOnly = v;
    notifyListeners();
  }

  /// syncNow() được gọi khi đang có lượt chạy: chạy thêm 1 lượt sau khi lượt hiện tại xong (W-18 #5).
  bool _syncAgain = false;

  Future<void> syncNow() async {
    if (!loggedIn) return;
    if (syncing) {
      _syncAgain = true;
      return;
    }
    syncing = true;
    notifyListeners();
    try {
      do {
        _syncAgain = false;
        final report = await runner.run();
        if (report == null) break;
        if (report.needsLogin) {
          lastSyncMessage = 'Hết phiên đăng nhập, cần đăng nhập lại';
        } else if (report.ok) {
          lastSyncMessage = 'Đã đồng bộ';
        } else {
          lastSyncMessage = report.message ?? 'Đồng bộ lỗi, sẽ thử lại';
        }
        _retryTimer?.cancel();
        if (report.shouldRetry) {
          _retryTimer = Timer(runner.nextDelay, () {
            if (online) syncNow();
          });
        }
        await reload();
        // Lỗi mạng/server đã có hẹn giờ thử lại, hết phiên thì chạy lại cũng vô ích.
        if (report.shouldRetry || report.needsLogin) break;
      } while (_syncAgain && loggedIn);
    } finally {
      _syncAgain = false;
      syncing = false;
      notifyListeners();
    }
  }

  @override
  void dispose() {
    _sub?.cancel();
    _retryTimer?.cancel();
    super.dispose();
  }
}
