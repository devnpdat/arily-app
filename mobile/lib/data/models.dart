import 'dart:convert';

import 'package:uuid/uuid.dart';

import '../api/api_contract.dart';

enum OutboxStatus {
  pending('Pending'),
  synced('Synced'),
  rejected('Rejected');

  const OutboxStatus(this.wire);
  final String wire;

  static OutboxStatus parse(String? v) =>
      OutboxStatus.values.firstWhere((s) => s.wire == v, orElse: () => OutboxStatus.pending);

  String get label {
    switch (this) {
      case OutboxStatus.pending:
        return 'Chưa gửi';
      case OutboxStatus.synced:
        return 'Đã gửi';
      case OutboxStatus.rejected:
        return 'Lỗi';
    }
  }
}

/// Sinh 1 lần khi tạo bản ghi offline, giữ nguyên khi gửi lại: Guid dạng chuỗi 32 hex.
String newClientRequestId() => const Uuid().v4().replaceAll('-', '');

/// Số phiếu offline: "TAM-" + 8 ký tự hex lấy từ clientRequestId.
String generateTicketNo(String clientRequestId) =>
    '${ApiContract.ticketNoPrefix}${clientRequestId.replaceAll('-', '').substring(0, 8).toLowerCase()}';

class OutboxItem {
  const OutboxItem({
    required this.clientRequestId,
    required this.type,
    required this.payloadJson,
    required this.createdAt,
    this.status = OutboxStatus.pending,
    this.serverId,
    this.error,
  });

  final String clientRequestId;
  final String type;
  final String payloadJson;
  final DateTime createdAt; // UTC
  final OutboxStatus status;
  final String? serverId;
  final String? error;

  Map<String, dynamic> get payload => jsonDecode(payloadJson) as Map<String, dynamic>;

  OutboxItem copyWith({OutboxStatus? status, String? serverId, String? error, bool clearError = false}) =>
      OutboxItem(
        clientRequestId: clientRequestId,
        type: type,
        payloadJson: payloadJson,
        createdAt: createdAt,
        status: status ?? this.status,
        serverId: serverId ?? this.serverId,
        error: clearError ? null : (error ?? this.error),
      );

  Map<String, Object?> toRow() => {
        'clientRequestId': clientRequestId,
        'type': type,
        'payloadJson': payloadJson,
        'createdAt': createdAt.toUtc().toIso8601String(),
        'status': status.wire,
        'serverId': serverId,
        'error': error,
      };

  factory OutboxItem.fromRow(Map<String, Object?> r) => OutboxItem(
        clientRequestId: r['clientRequestId'] as String,
        type: r['type'] as String,
        payloadJson: r['payloadJson'] as String,
        createdAt: DateTime.parse(r['createdAt'] as String).toUtc(),
        status: OutboxStatus.parse(r['status'] as String?),
        serverId: r['serverId'] as String?,
        error: r['error'] as String?,
      );
}

enum WeightUnit {
  kg('kg', 1, 'Kg'),
  yen('yến', 10, 'Yen'),
  ta('tạ', 100, 'Ta'),
  tan('tấn', 1000, 'Tan');

  const WeightUnit(this.label, this.kgFactor, this.apiCode);
  final String label;
  final int kgFactor;
  final String apiCode;

  static WeightUnit fromApiCode(String? code) =>
      WeightUnit.values.firstWhere((u) => u.apiCode == code, orElse: () => WeightUnit.kg);
}

double _round3(double v) => (v * 1000).round() / 1000;

/// Payload WeighingTicket. Cân luôn lưu theo kg; [unit] chỉ là đơn vị người dùng nhập/hiển thị.
class WeighingTicketData {
  const WeighingTicketData({
    required this.purchaseOrderId,
    required this.ticketNo,
    required this.unit,
    required this.grossWeightKg,
    required this.tareWeightKg,
    required this.weighedAt,
    this.impurityPercent = 0,
    this.moisturePercent = 0,
    this.scaleId,
    this.note,
  });

  final String purchaseOrderId;
  final String ticketNo;
  final WeightUnit unit;
  final double grossWeightKg;
  final double tareWeightKg;
  final DateTime weighedAt; // UTC
  final double impurityPercent;
  final double moisturePercent;
  final String? scaleId;
  final String? note;

  /// Dựng từ số người dùng nhập theo [unit] (vd 12,5 tạ).
  factory WeighingTicketData.fromInput({
    required String purchaseOrderId,
    required String ticketNo,
    required WeightUnit unit,
    required double grossInUnit,
    required double tareInUnit,
    required DateTime weighedAt,
    double impurityPercent = 0,
    double moisturePercent = 0,
    String? scaleId,
    String? note,
  }) =>
      WeighingTicketData(
        purchaseOrderId: purchaseOrderId,
        ticketNo: ticketNo,
        unit: unit,
        grossWeightKg: _round3(grossInUnit * unit.kgFactor),
        tareWeightKg: _round3(tareInUnit * unit.kgFactor),
        weighedAt: weighedAt,
        impurityPercent: impurityPercent,
        moisturePercent: moisturePercent,
        scaleId: scaleId,
        note: note,
      );

  double get netKg => _round3(grossWeightKg - tareWeightKg);
  double get grossInUnit => _round3(grossWeightKg / unit.kgFactor);
  double get tareInUnit => _round3(tareWeightKg / unit.kgFactor);
  double get netInUnit => _round3(netKg / unit.kgFactor);

  Map<String, dynamic> toPayload() => {
        ApiContract.wtPurchaseOrderId: purchaseOrderId,
        ApiContract.wtTicketNo: ticketNo,
        ApiContract.wtInputUnit: unit.apiCode,
        ApiContract.wtGrossWeightKg: grossWeightKg,
        ApiContract.wtTareWeightKg: tareWeightKg,
        ApiContract.wtWeighedAt: weighedAt.toUtc().toIso8601String(),
        ApiContract.wtImpurityPercent: impurityPercent,
        ApiContract.wtMoisturePercent: moisturePercent,
        ApiContract.wtConfirmOverThreshold: false,
        ApiContract.wtScaleId: scaleId,
        ApiContract.wtNote: note,
      };

  factory WeighingTicketData.fromPayload(Map<String, dynamic> p) => WeighingTicketData(
        purchaseOrderId: '${p[ApiContract.wtPurchaseOrderId]}',
        ticketNo: '${p[ApiContract.wtTicketNo]}',
        unit: WeightUnit.fromApiCode(p[ApiContract.wtInputUnit] as String?),
        grossWeightKg: (p[ApiContract.wtGrossWeightKg] as num).toDouble(),
        tareWeightKg: (p[ApiContract.wtTareWeightKg] as num).toDouble(),
        weighedAt: DateTime.parse(p[ApiContract.wtWeighedAt] as String).toUtc(),
        impurityPercent: (p[ApiContract.wtImpurityPercent] as num?)?.toDouble() ?? 0,
        moisturePercent: (p[ApiContract.wtMoisturePercent] as num?)?.toDouble() ?? 0,
        scaleId: p[ApiContract.wtScaleId]?.toString(),
        note: p[ApiContract.wtNote] as String?,
      );
}

/// Kết quả đọc số tiền người dùng nhập: hoặc [value] (VND nguyên, > 0) hoặc [error] tiếng Việt.
class AmountParse {
  const AmountParse.ok(int this.value) : error = null;
  const AmountParse.fail(String this.error) : value = null;
  final int? value;
  final String? error;
  bool get ok => value != null;
}

/// Đọc số tiền VND. Chấp nhận "5000000" hoặc "5.000.000" (dấu chấm chỉ là phân cách hàng nghìn).
/// Chặn rỗng, ≤ 0, số lẻ (có dấu phẩy hoặc dấu chấm sai vị trí) và số quá lớn.
AmountParse parseVndAmount(String input, {String emptyMessage = 'Nhập số tiền'}) {
  final s = input.trim().replaceAll(' ', '');
  if (s.isEmpty) return AmountParse.fail(emptyMessage);
  if (s.startsWith('-')) return const AmountParse.fail('Số tiền phải lớn hơn 0');
  final plain = RegExp(r'^\d+$');
  final grouped = RegExp(r'^\d{1,3}(\.\d{3})+$');
  if (!plain.hasMatch(s) && !grouped.hasMatch(s)) {
    if (s.contains(',') || s.contains('.')) {
      return const AmountParse.fail('Số tiền phải là số nguyên đồng, không nhập số lẻ');
    }
    return const AmountParse.fail('Số tiền không hợp lệ');
  }
  final digits = s.replaceAll('.', '');
  if (digits.length > 12) return const AmountParse.fail('Số tiền quá lớn');
  final v = int.parse(digits);
  if (v <= 0) return const AmountParse.fail('Số tiền phải lớn hơn 0');
  return AmountParse.ok(v);
}

/// Tên hiển thị của hình thức chi (màn hình chỉ cho chọn Cash/BankTransfer).
String paymentMethodLabel(String code) => switch (code) {
      'Cash' => 'Tiền mặt',
      'BankTransfer' => 'Chuyển khoản',
      'VietQr' => 'VietQR',
      'EWallet' => 'Ví điện tử',
      _ => 'Khác',
    };

/// Dựng bản ghi outbox cho tạm ứng; clientRequestId sinh một lần ở đây.
OutboxItem buildAdvanceOutboxItem(PurchaseAdvanceData data, {String? clientRequestId, DateTime? now}) =>
    OutboxItem(
      clientRequestId: clientRequestId ?? newClientRequestId(),
      type: ApiContract.typePurchaseAdvance,
      payloadJson: jsonEncode(data.toPayload()),
      createdAt: (now ?? DateTime.now()).toUtc(),
    );

/// Payload FarmerPayment (trả tiền nông dân) theo hợp đồng sync.
class FarmerPaymentData {
  const FarmerPaymentData({
    required this.farmerId,
    required this.amount,
    required this.paymentMethod,
    required this.paidAt,
    this.note,
  });

  final String farmerId;
  final int amount; // VND, số nguyên
  final String paymentMethod; // 'Cash' | 'BankTransfer'
  final DateTime paidAt;
  final String? note;

  Map<String, dynamic> toPayload() => {
        ApiContract.fpFarmerId: farmerId,
        ApiContract.fpAmount: amount,
        ApiContract.fpPaymentMethod: paymentMethod,
        ApiContract.fpPaidAt: paidAt.toUtc().toIso8601String(),
        ApiContract.fpNote: note,
      };

  factory FarmerPaymentData.fromPayload(Map<String, dynamic> p) => FarmerPaymentData(
        farmerId: '${p[ApiContract.fpFarmerId]}',
        amount: (p[ApiContract.fpAmount] as num).toInt(),
        paymentMethod: '${p[ApiContract.fpPaymentMethod]}',
        paidAt: DateTime.parse(p[ApiContract.fpPaidAt] as String).toUtc(),
        note: p[ApiContract.fpNote] as String?,
      );
}

/// Dựng bản ghi outbox cho khoản trả nông dân; clientRequestId sinh một lần ở đây.
OutboxItem buildPaymentOutboxItem(FarmerPaymentData data, {String? clientRequestId, DateTime? now}) =>
    OutboxItem(
      clientRequestId: clientRequestId ?? newClientRequestId(),
      type: ApiContract.typeFarmerPayment,
      payloadJson: jsonEncode(data.toPayload()),
      createdAt: (now ?? DateTime.now()).toUtc(),
    );

/// Payload Farmer (tạo nông dân khi offline) theo CreateUpdateFarmerDto.
class FarmerData {
  const FarmerData({
    required this.fullName,
    required this.phoneNumber,
    this.address,
    this.note,
    this.nickName,
    this.code = '',
  });

  final String fullName;
  final String phoneNumber;
  final String? address;
  final String? note;
  final String? nickName;
  final String code; // '' = server tự sinh

  Map<String, dynamic> toPayload() => {
        ApiContract.fmCode: code,
        ApiContract.fmNickName: nickName,
        ApiContract.fmFullName: fullName,
        ApiContract.fmPhoneNumber: phoneNumber,
        ApiContract.fmAddress: address,
        ApiContract.fmNote: note,
        ApiContract.fmStatus: 1,
      };

  factory FarmerData.fromPayload(Map<String, dynamic> p) => FarmerData(
        fullName: '${p[ApiContract.fmFullName]}',
        phoneNumber: '${p[ApiContract.fmPhoneNumber]}',
        address: p[ApiContract.fmAddress] as String?,
        note: p[ApiContract.fmNote] as String?,
        nickName: p[ApiContract.fmNickName] as String?,
        code: (p[ApiContract.fmCode] ?? '') as String,
      );
}

OutboxItem buildFarmerOutboxItem(FarmerData data, {String? clientRequestId, DateTime? now}) => OutboxItem(
      clientRequestId: clientRequestId ?? newClientRequestId(),
      type: ApiContract.typeFarmer,
      payloadJson: jsonEncode(data.toPayload()),
      createdAt: (now ?? DateTime.now()).toUtc(),
    );

/// Ngày giờ VN (UTC+7) của một thời điểm, chỉ lấy phần ngày: dùng để gộp tạm ứng cùng ngày.
DateTime vnDay(DateTime utc) {
  final t = utc.toUtc().add(const Duration(hours: 7));
  return DateTime.utc(t.year, t.month, t.day);
}

/// Tổng tiền mặt (tạm ứng + trả nông dân) của một nông dân trong ngày VN chứa [at], đang có ở máy.
/// Không tính bản bị từ chối (server không ghi nhận).
int cashAdvanceTotalSameVnDay(List<OutboxItem> items, String farmerId, DateTime at) {
  final day = vnDay(at);
  var total = 0;
  for (final i in items) {
    if (i.status == OutboxStatus.rejected) continue;
    final String fid, method;
    final int amount;
    final DateTime at0;
    if (i.type == ApiContract.typePurchaseAdvance) {
      final d = PurchaseAdvanceData.fromPayload(i.payload);
      (fid, method, amount, at0) = (d.farmerId, d.paymentMethod, d.amount, d.advancedAt);
    } else if (i.type == ApiContract.typeFarmerPayment) {
      final d = FarmerPaymentData.fromPayload(i.payload);
      (fid, method, amount, at0) = (d.farmerId, d.paymentMethod, d.amount, d.paidAt);
    } else {
      continue;
    }
    if (fid != farmerId || method != 'Cash' || vnDay(at0) != day) continue;
    total += amount;
  }
  return total;
}

/// Có nên cảnh báo tiền mặt không (không chặn). Giống CashPaymentWarning.IsOverThreshold phía server:
/// threshold ≤ 0 = tắt; chỉ áp cho tiền mặt; cảnh báo khi số tiền hoặc (tổng cùng ngày + số tiền) ≥ ngưỡng.
bool shouldWarnCashAdvance({
  required String paymentMethod,
  required int amount,
  required int sameDayCashBefore,
  required int threshold,
}) {
  if (threshold <= 0 || paymentMethod != 'Cash') return false;
  return amount >= threshold || sameDayCashBefore + amount >= threshold;
}

/// Payload PurchaseAdvance theo hợp đồng sync.
class PurchaseAdvanceData {
  const PurchaseAdvanceData({
    required this.purchaseOrderId,
    required this.farmerId,
    required this.amount,
    required this.paymentMethod,
    required this.advancedAt,
    this.note,
  });

  final String purchaseOrderId;
  final String farmerId;
  final int amount; // VND, số nguyên
  final String paymentMethod; // ApiContract.paymentMethods
  final DateTime advancedAt;
  final String? note;

  Map<String, dynamic> toPayload() => {
        ApiContract.paPurchaseOrderId: purchaseOrderId,
        ApiContract.paFarmerId: farmerId,
        ApiContract.paAmount: amount,
        ApiContract.paPaymentMethod: paymentMethod,
        ApiContract.paAdvancedAt: advancedAt.toUtc().toIso8601String(),
        ApiContract.paNote: note,
      };

  factory PurchaseAdvanceData.fromPayload(Map<String, dynamic> p) => PurchaseAdvanceData(
        purchaseOrderId: '${p[ApiContract.paPurchaseOrderId]}',
        farmerId: '${p[ApiContract.paFarmerId]}',
        amount: (p[ApiContract.paAmount] as num).toInt(),
        paymentMethod: '${p[ApiContract.paPaymentMethod]}',
        advancedAt: DateTime.parse(p[ApiContract.paAdvancedAt] as String).toUtc(),
        note: p[ApiContract.paNote] as String?,
      );
}

// ---- Dữ liệu tham chiếu (cache) ----

/// Parse ngày "yyyy-MM-dd" thành ngày UTC (không lệch múi giờ).
DateTime? parseDateOnly(Object? v) {
  if (v is! String || v.length < 10) return null;
  final d = DateTime.tryParse(v.substring(0, 10));
  return d == null ? null : DateTime.utc(d.year, d.month, d.day);
}

bool _active(Map<String, dynamic> j) => j[ApiContract.isActiveKey] != false;

class Farmer {
  const Farmer({required this.id, required this.fullName, this.maskedPhone, this.isActive = true});
  final String id;
  final String fullName;
  final String? maskedPhone; // server đã che sẵn
  final bool isActive;

  factory Farmer.fromJson(Map<String, dynamic> j) => Farmer(
        id: '${j[ApiContract.idKey]}',
        fullName: (j[ApiContract.farmerFullName] ?? '') as String,
        maskedPhone: j[ApiContract.farmerMaskedPhone] as String?,
        isActive: _active(j),
      );
}

class Product {
  const Product({required this.id, required this.code, required this.name, this.unitOfMeasureId, this.isActive = true});
  final String id;
  final String code;
  final String name;
  final String? unitOfMeasureId;
  final bool isActive;

  factory Product.fromJson(Map<String, dynamic> j) => Product(
        id: '${j[ApiContract.idKey]}',
        code: (j[ApiContract.codeKey] ?? '') as String,
        name: (j[ApiContract.nameKey] ?? '') as String,
        unitOfMeasureId: j[ApiContract.productUnitOfMeasureId]?.toString(),
        isActive: _active(j),
      );
}

class UnitOfMeasure {
  const UnitOfMeasure({required this.id, required this.code, required this.name, this.isActive = true});
  final String id;
  final String code;
  final String name;
  final bool isActive;

  factory UnitOfMeasure.fromJson(Map<String, dynamic> j) => UnitOfMeasure(
        id: '${j[ApiContract.idKey]}',
        code: (j[ApiContract.codeKey] ?? '') as String,
        name: (j[ApiContract.nameKey] ?? '') as String,
        isActive: _active(j),
      );
}

class PricePoint {
  const PricePoint({
    required this.id,
    required this.productId,
    required this.effectiveDate,
    required this.unitPricePerKg,
    this.sessionNo,
    this.grade,
    this.version,
  });
  final String id;
  final String productId;
  final DateTime? effectiveDate;
  final int? sessionNo;
  final String? grade;
  final double unitPricePerKg;
  final int? version;

  factory PricePoint.fromJson(Map<String, dynamic> j) => PricePoint(
        id: '${j[ApiContract.idKey]}',
        productId: '${j[ApiContract.priceProductId]}',
        effectiveDate: parseDateOnly(j[ApiContract.priceEffectiveDate]),
        sessionNo: (j[ApiContract.priceSessionNo] as num?)?.toInt(),
        grade: j[ApiContract.priceGrade]?.toString(),
        unitPricePerKg: (j[ApiContract.priceUnitPricePerKg] as num).toDouble(),
        version: (j[ApiContract.priceVersion] as num?)?.toInt(),
      );
}

class Scale {
  const Scale({
    required this.id,
    required this.code,
    this.name,
    this.maxCapacityKg,
    this.divisionKg,
    this.verificationExpiresAt,
    this.isActive = true,
  });
  final String id;
  final String code;
  final String? name;
  final double? maxCapacityKg;
  final double? divisionKg;
  final DateTime? verificationExpiresAt; // ngày (UTC 00:00), hết hạn sau hết ngày này
  final bool isActive;

  factory Scale.fromJson(Map<String, dynamic> j) => Scale(
        id: '${j[ApiContract.idKey]}',
        code: (j[ApiContract.codeKey] ?? '') as String,
        name: j[ApiContract.nameKey] as String?,
        maxCapacityKg: (j[ApiContract.scaleMaxCapacityKg] as num?)?.toDouble(),
        divisionKg: (j[ApiContract.scaleDivisionKg] as num?)?.toDouble(),
        verificationExpiresAt: parseDateOnly(j[ApiContract.scaleVerificationExpiresAt]),
        isActive: _active(j),
      );
}

class PurchaseOrder {
  const PurchaseOrder({
    required this.id,
    required this.orderNo,
    required this.farmerId,
    required this.productId,
    this.gardenId,
    this.unitPrice,
    required this.status,
    this.purchaseDate,
  });
  final String id;
  final String orderNo;
  final String farmerId;
  final String productId;
  final String? gardenId;
  final double? unitPrice; // VND/kg; null hoặc ≤ 0 = chưa chốt giá
  final String status;
  final DateTime? purchaseDate;

  /// Đơn Completed/Cancelled bị ẩn khỏi danh sách cân mới.
  bool get isOpenForNewTicket => !ApiContract.poStatusesHiddenFromNewTicket.contains(status);

  double? get pricePerKgOrNull => (unitPrice != null && unitPrice! > 0) ? unitPrice : null;

  factory PurchaseOrder.fromJson(Map<String, dynamic> j) => PurchaseOrder(
        id: '${j[ApiContract.idKey]}',
        orderNo: (j[ApiContract.poOrderNo] ?? '') as String,
        farmerId: '${j[ApiContract.poFarmerId]}',
        productId: '${j[ApiContract.poProductId]}',
        gardenId: j[ApiContract.poGardenId]?.toString(),
        unitPrice: (j[ApiContract.poUnitPrice] as num?)?.toDouble(),
        status: (j[ApiContract.poStatus] ?? '') as String,
        purchaseDate: parseDateOnly(j[ApiContract.poPurchaseDate]),
      );
}
