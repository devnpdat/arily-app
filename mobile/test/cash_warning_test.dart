import 'dart:convert';

import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/ui/advance_screens.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

OutboxItem _advance(String farmer, int amount, DateTime at, {String method = 'Cash'}) =>
    buildAdvanceOutboxItem(
      PurchaseAdvanceData(
        purchaseOrderId: 'po1',
        farmerId: farmer,
        amount: amount,
        paymentMethod: method,
        advancedAt: at,
      ),
      now: at,
    );

http.Response _json(Object b) =>
    http.Response(jsonEncode(b), 200, headers: {'content-type': 'application/json; charset=utf-8'});

void main() {
  group('shouldWarnCashAdvance', () {
    test('một khoản từ ngưỡng thì cảnh báo, dưới ngưỡng thì không', () {
      bool w(int amount, {int before = 0, int t = 5000000, String m = 'Cash'}) => shouldWarnCashAdvance(
          paymentMethod: m, amount: amount, sameDayCashBefore: before, threshold: t);
      expect(w(5000000), isTrue);
      expect(w(4999999), isFalse);
      expect(w(2000000, before: 3000000), isTrue);
      expect(w(1000000, before: 3000000), isFalse);
    });

    test('chuyển khoản hoặc ngưỡng ≤ 0 thì không cảnh báo', () {
      expect(
          shouldWarnCashAdvance(paymentMethod: 'BankTransfer', amount: 9000000, sameDayCashBefore: 0, threshold: 5000000),
          isFalse);
      expect(shouldWarnCashAdvance(paymentMethod: 'Cash', amount: 9000000, sameDayCashBefore: 0, threshold: 0), isFalse);
      expect(shouldWarnCashAdvance(paymentMethod: 'Cash', amount: 9000000, sameDayCashBefore: 0, threshold: -1), isFalse);
    });
  });

  group('cashAdvanceTotalSameVnDay', () {
    // 2026-12-30 03:00 UTC = 10:00 ngày 30 VN.
    final at = DateTime.utc(2026, 12, 30, 3);

    test('chỉ cộng tiền mặt cùng nông dân cùng ngày VN, bỏ bản bị từ chối', () {
      final rejected = _advance('f1', 9000000, at);
      final list = [
        _advance('f1', 3000000, at),
        _advance('f1', 1000000, DateTime.utc(2026, 12, 29, 17, 30)), // 00:30 ngày 30 VN: cùng ngày
        _advance('f1', 700000, DateTime.utc(2026, 12, 29, 16, 59)), // 23:59 ngày 29 VN: khác ngày
        _advance('f2', 800000, at), // nông dân khác
        _advance('f1', 600000, at, method: 'BankTransfer'), // không phải tiền mặt
        rejected.copyWith(status: OutboxStatus.rejected, error: 'x'),
      ];
      expect(cashAdvanceTotalSameVnDay(list, 'f1', at), 4000000);
    });

    test('vnDay đổi ngày đúng lúc 17:00 UTC', () {
      expect(vnDay(DateTime.utc(2026, 12, 30, 16, 59)), DateTime.utc(2026, 12, 30));
      expect(vnDay(DateTime.utc(2026, 12, 30, 17, 0)), DateTime.utc(2026, 12, 31));
    });
  });

  group('hộp thoại cảnh báo', () {
    Future<void> open(WidgetTester tester, List<bool> result) async {
      await tester.pumpWidget(MaterialApp(
        home: Builder(
          builder: (ctx) => ElevatedButton(
            onPressed: () async => result.add(await showCashWarningDialog(ctx, 5000000)),
            child: const Text('mở'),
          ),
        ),
      ));
      await tester.tap(find.text('mở'));
      await tester.pumpAndSettle();
    }

    testWidgets('hiện lời cảnh báo với 2 nút, "Vẫn lưu" trả true', (tester) async {
      final result = <bool>[];
      await open(tester, result);
      expect(find.text(cashWarningMessage(5000000)), findsOneWidget);
      expect(find.textContaining('chuyển khoản'), findsOneWidget);
      expect(find.text('Sửa lại'), findsOneWidget);
      expect(find.text('Vẫn lưu'), findsOneWidget);
      await tester.tap(find.text('Vẫn lưu'));
      await tester.pumpAndSettle();
      expect(result, [true]);
      expect(find.text('Sửa lại'), findsNothing);
    });

    testWidgets('"Sửa lại" trả false', (tester) async {
      final result = <bool>[];
      await open(tester, result);
      await tester.tap(find.text('Sửa lại'));
      await tester.pumpAndSettle();
      expect(result, [false]);
    });
  });

  group('đồng bộ ngưỡng và cờ', () {
    SyncClient clientFor(InMemoryLocalStore store, http.Response Function(http.Request) h) => SyncClient(
          baseUrl: 'https://example.test',
          httpClient: MockClient((req) async => h(req)),
          store: store,
          tokenProvider: () async => 'tok',
          timeout: const Duration(seconds: 2),
        );

    test('pull lưu nonCashThresholdVnd, kể cả 0 (tắt)', () async {
      final store = InMemoryLocalStore();
      final c = clientFor(store, (_) => _json({'serverTime': 'T1', 'nextSince': 'T1', 'hasMore': false, 'nonCashThresholdVnd': 7000000}));
      await c.pull();
      expect(await store.getState(ApiContract.stateNonCashThreshold), '7000000');

      final off = clientFor(store, (_) => _json({'serverTime': 'T2', 'nextSince': 'T2', 'hasMore': false, 'nonCashThresholdVnd': 0}));
      await off.pull();
      expect(await store.getState(ApiContract.stateNonCashThreshold), '0');
    });

    test('pull từ server cũ không có trường này thì giữ giá trị đã lưu', () async {
      final store = InMemoryLocalStore();
      await store.setState(ApiContract.stateNonCashThreshold, '6000000');
      final c = clientFor(store, (_) => _json({'serverTime': 'T1', 'nextSince': 'T1', 'hasMore': false}));
      await c.pull();
      expect(await store.getState(ApiContract.stateNonCashThreshold), '6000000');
    });

    test('push Created với cờ true thì lưu cờ; Duplicate hoặc false thì không', () async {
      final store = InMemoryLocalStore();
      final at = DateTime.utc(2026, 12, 30, 3);
      final a = _advance('f1', 5000000, at);
      final b = _advance('f1', 100000, at.add(const Duration(minutes: 1)));
      final c = _advance('f1', 100000, at.add(const Duration(minutes: 2)));
      for (final i in [a, b, c]) {
        await store.insertOutbox(i);
      }
      final client = clientFor(
        store,
        (_) => _json({
          'results': [
            {'clientRequestId': a.clientRequestId, 'status': 'Created', 'serverId': 's1', 'cashOverNonCashThreshold': true},
            {'clientRequestId': b.clientRequestId, 'status': 'Created', 'serverId': 's2', 'cashOverNonCashThreshold': false},
            {'clientRequestId': c.clientRequestId, 'status': 'Duplicate', 'serverId': 's3', 'cashOverNonCashThreshold': false},
          ],
        }),
      );
      await client.push();
      expect(await store.getState('${ApiContract.stateCashWarnPrefix}${a.clientRequestId}'), '1');
      expect(await store.getState('${ApiContract.stateCashWarnPrefix}${b.clientRequestId}'), isNull);
      expect(await store.getState('${ApiContract.stateCashWarnPrefix}${c.clientRequestId}'), isNull);
    });
  });
}
