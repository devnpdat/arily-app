import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/debt_cache.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  late InMemoryLocalStore store;
  late DebtCache cache;

  setUp(() {
    store = InMemoryLocalStore();
    cache = DebtCache(store);
  });

  test('chưa lưu gì: trả null', () async {
    expect(await cache.loadBalances(), isNull);
    expect(await cache.loadLedger('f1'), isNull);
  });

  test('ghi rồi đọc số dư, updatedAt đổi về UTC', () async {
    final now = DateTime.utc(2026, 12, 30, 8, 15);
    await cache.saveBalances([
      {'farmerId': '1', 'farmerName': 'Nguyễn Văn An', 'balance': 4000000},
    ], 4000000, now: now.toLocal());

    final s = (await cache.loadBalances())!;
    expect(s.total, 4000000);
    expect(s.items.single['farmerName'], 'Nguyễn Văn An');
    expect(s.updatedAt, now);
    expect(s.updatedAt.isUtc, isTrue);
  });

  test('ghi đè: lần lưu sau thay lần trước', () async {
    await cache.saveBalances([{'farmerId': '1'}], 1, now: DateTime.utc(2026, 12, 1));
    await cache.saveBalances([], 0, now: DateTime.utc(2026, 12, 2));
    final s = (await cache.loadBalances())!;
    expect(s.items, isEmpty);
    expect(s.total, 0);
    expect(s.updatedAt, DateTime.utc(2026, 12, 2));
  });

  test('sổ nợ: tách theo nông dân, chỉ giữ debtLedgerKeep dòng đầu', () async {
    final rows = [for (var i = 0; i < ApiContract.debtLedgerKeep + 10; i++) <String, dynamic>{'id': 'l$i'}];
    await cache.saveLedger('f1', rows, now: DateTime.utc(2026, 12, 30));

    final s = (await cache.loadLedger('f1'))!;
    expect(s.rows, hasLength(ApiContract.debtLedgerKeep));
    expect(s.rows.first['id'], 'l0');
    expect(s.rows.last['id'], 'l${ApiContract.debtLedgerKeep - 1}');
    expect(s.updatedAt, DateTime.utc(2026, 12, 30));
    expect(await cache.loadLedger('f2'), isNull);
  });

  test('dữ liệu hỏng hoặc thiếu updatedAt: trả null, không ném lỗi', () async {
    await store.setState(ApiContract.stateDebtBalances, '{không phải json');
    expect(await cache.loadBalances(), isNull);

    await store.setState(ApiContract.stateDebtBalances, '[1, 2]');
    expect(await cache.loadBalances(), isNull);

    await store.setState(ApiContract.stateDebtLedger('f1'), '{"rows": []}');
    expect(await cache.loadLedger('f1'), isNull);
  });
}
