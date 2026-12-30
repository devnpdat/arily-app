import 'dart:convert';

import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/receipt/receipt_builder.dart' show formatVnd;
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  group('parseVndAmount', () {
    test('chấp nhận số nguyên và dấu chấm nghìn', () {
      expect(parseVndAmount('5000000').value, 5000000);
      expect(parseVndAmount('5.000.000').value, 5000000);
      expect(parseVndAmount(' 1.500 ').value, 1500);
    });

    test('chặn rỗng, 0, âm', () {
      expect(parseVndAmount('').ok, isFalse);
      expect(parseVndAmount('0').error, 'Số tiền phải lớn hơn 0');
      expect(parseVndAmount('000').ok, isFalse);
      expect(parseVndAmount('-5000').error, 'Số tiền phải lớn hơn 0');
    });

    test('chặn số lẻ và sai định dạng', () {
      expect(parseVndAmount('1000,5').ok, isFalse);
      expect(parseVndAmount('1000.5').ok, isFalse);
      expect(parseVndAmount('1.5').error, contains('số nguyên'));
      expect(parseVndAmount('12a').error, 'Số tiền không hợp lệ');
    });

    test('chặn số quá lớn', () {
      expect(parseVndAmount('1234567890123').error, 'Số tiền quá lớn');
    });
  });

  test('formatVnd', () {
    expect(formatVnd(5000000), '5.000.000 đ');
    expect(formatVnd(500), '500 đ');
    expect(formatVnd(1234), '1.234 đ');
  });

  test('buildAdvanceOutboxItem đúng type, payload và clientRequestId 32 hex', () {
    final d = PurchaseAdvanceData(
      purchaseOrderId: 'po1',
      farmerId: 'f1',
      amount: 5000000,
      paymentMethod: 'BankTransfer',
      advancedAt: DateTime.utc(2026, 12, 30, 1),
      note: 'Ứng vụ sầu riêng',
    );
    final item = buildAdvanceOutboxItem(d, now: DateTime.utc(2026, 12, 30, 1));
    expect(item.type, 'PurchaseAdvance');
    expect(item.status, OutboxStatus.pending);
    expect(item.clientRequestId, matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(item.payload, {
      'purchaseOrderId': 'po1',
      'farmerId': 'f1',
      'amount': 5000000,
      'paymentMethod': 'BankTransfer',
      'advancedAt': '2026-12-30T01:00:00.000Z',
      'note': 'Ứng vụ sầu riêng',
    });
    expect(item.payload['amount'], isA<int>());
    expect(PurchaseAdvanceData.fromPayload(item.payload).amount, 5000000);
  });

  group('push chung hàng đợi với phiếu cân', () {
    http.Response json(Object b) =>
        http.Response(jsonEncode(b), 200, headers: {'content-type': 'application/json; charset=utf-8'});

    test('gửi đúng type/payload và xử lý Created, Duplicate, Rejected', () async {
      final store = InMemoryLocalStore();
      OutboxItem mk(String note, int minute) => buildAdvanceOutboxItem(
            PurchaseAdvanceData(
              purchaseOrderId: 'po1',
              farmerId: 'f1',
              amount: 1000000,
              paymentMethod: 'Cash',
              advancedAt: DateTime.utc(2026, 12, 30, 1, minute),
              note: note,
            ),
            now: DateTime.utc(2026, 12, 30, 1, minute),
          );
      final a = mk('a', 1), b = mk('b', 2), c = mk('c', 3);
      for (final i in [a, b, c]) {
        await store.insertOutbox(i);
      }
      Map<String, dynamic>? sent;
      final client = SyncClient(
        baseUrl: 'https://example.test',
        httpClient: MockClient((req) async {
          sent = jsonDecode(req.body) as Map<String, dynamic>;
          return json({
            'results': [
              {'clientRequestId': a.clientRequestId, 'status': 'Created', 'serverId': 'srv-a'},
              {'clientRequestId': b.clientRequestId, 'status': 'Duplicate', 'serverId': 'srv-b'},
              {
                'clientRequestId': c.clientRequestId,
                'status': 'Rejected',
                'errorCode': 'X',
                'errorMessage': 'Đơn mua đã hoàn tất, không thể tạm ứng',
              },
            ],
          });
        }),
        store: store,
        tokenProvider: () async => 'tok',
        timeout: const Duration(seconds: 2),
      );

      final out = await client.push();

      final items = (sent!['items'] as List).cast<Map<String, dynamic>>();
      expect(items.map((e) => e['type']), everyElement(ApiContract.typePurchaseAdvance));
      expect(items.first['payload'], containsPair('amount', 1000000));
      expect(items.first['payload'], containsPair('paymentMethod', 'Cash'));
      expect(out.created, 1);
      expect(out.duplicate, 1);
      expect(out.rejected, 1);

      expect((await store.getOutbox(a.clientRequestId))!.status, OutboxStatus.synced);
      expect((await store.getOutbox(a.clientRequestId))!.serverId, 'srv-a');
      expect((await store.getOutbox(b.clientRequestId))!.status, OutboxStatus.synced);
      final rej = (await store.getOutbox(c.clientRequestId))!;
      expect(rej.status, OutboxStatus.rejected);
      expect(rej.error, 'Đơn mua đã hoàn tất, không thể tạm ứng');
    });
  });
}
