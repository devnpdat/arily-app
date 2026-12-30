import 'dart:convert';

import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

OutboxItem _item(String id, {int minute = 0}) => OutboxItem(
      clientRequestId: id,
      type: ApiContract.typeWeighingTicket,
      payloadJson: jsonEncode({'farmerId': 'f1', 'productId': 'p1'}),
      createdAt: DateTime.utc(2026, 12, 30, 1, minute),
    );

http.Response _json(Object body, [int code = 200]) => http.Response(
      jsonEncode(body),
      code,
      headers: {'content-type': 'application/json; charset=utf-8'},
    );

SyncClient _client(InMemoryLocalStore store, MockClientHandler h) => SyncClient(
      baseUrl: 'https://example.test',
      httpClient: MockClient(h),
      store: store,
      tokenProvider: () async => 'tok',
      timeout: const Duration(seconds: 2),
    );

void main() {
  group('id và số phiếu offline', () {
    test('clientRequestId là 32 hex, ticketNo là TAM- + 8 hex', () {
      final id = newClientRequestId();
      expect(id, matches(RegExp(r'^[0-9a-f]{32}$')));
      expect(newClientRequestId(), isNot(id));
      expect(generateTicketNo(id), matches(RegExp(r'^TAM-[0-9a-f]{8}$')));
      expect(generateTicketNo(id), 'TAM-${id.substring(0, 8)}');
    });

    test('payload phiếu cân đúng khoá hợp đồng, quy đổi về kg', () {
      final d = WeighingTicketData.fromInput(
        purchaseOrderId: 'po1',
        ticketNo: 'TAM-0a1b2c3d',
        unit: WeightUnit.ta,
        grossInUnit: 12.5,
        tareInUnit: 0.5,
        weighedAt: DateTime.utc(2026, 12, 30, 1),
      );
      final p = d.toPayload();
      expect(p['inputUnit'], 'Ta');
      expect(p['grossWeightKg'], 1250);
      expect(p['tareWeightKg'], 50);
      expect(p['confirmOverThreshold'], false);
      expect(p['scaleId'], isNull);
      expect(p.keys.toSet(), {
        'purchaseOrderId', 'ticketNo', 'inputUnit', 'grossWeightKg', 'tareWeightKg', 'weighedAt',
        'impurityPercent', 'moisturePercent', 'confirmOverThreshold', 'scaleId', 'note'
      });
      expect(WeighingTicketData.fromPayload(p).netKg, 1200);
      expect(WeightUnit.yen.kgFactor, 10);
    });
  });

  group('push', () {
    test('Created/Duplicate -> Synced, Rejected giữ lại kèm lỗi', () async {
      final store = InMemoryLocalStore();
      await store.insertOutbox(_item('a', minute: 1));
      await store.insertOutbox(_item('b', minute: 2));
      await store.insertOutbox(_item('c', minute: 3));

      late http.Request seen;
      final c = _client(store, (req) async {
        seen = req;
        return _json({
          'results': [
            {'clientRequestId': 'a', 'status': 'Created', 'serverId': 'S1'},
            {'clientRequestId': 'b', 'status': 'Duplicate', 'serverId': 'S2'},
            {'clientRequestId': 'c', 'status': 'Rejected', 'errorCode': 'X', 'errorMessage': 'Nông dân không tồn tại'},
          ]
        });
      });

      final out = await c.push();
      expect(out.created, 1);
      expect(out.duplicate, 1);
      expect(out.rejected, 1);
      expect(out.ok, isTrue);
      expect((await store.getOutbox('a'))!.status, OutboxStatus.synced);
      expect((await store.getOutbox('a'))!.serverId, 'S1');
      expect((await store.getOutbox('b'))!.status, OutboxStatus.synced);
      final rej = (await store.getOutbox('c'))!;
      expect(rej.status, OutboxStatus.rejected);
      expect(rej.error, 'Nông dân không tồn tại');

      expect(seen.url.toString(), 'https://example.test/api/app/sync/push');
      expect(seen.headers['Authorization'], 'Bearer tok');
      final body = jsonDecode(seen.body) as Map<String, dynamic>;
      final items = body['items'] as List;
      expect(items, hasLength(3));
      expect(items.first['clientRequestId'], 'a');
      expect(items.first['type'], 'WeighingTicket');
      expect(items.first['clientCreatedAt'], isNotNull);
    });

    test('lỗi mạng giữ Pending', () async {
      final store = InMemoryLocalStore();
      await store.insertOutbox(_item('a'));
      final c = _client(store, (_) async => throw http.ClientException('offline'));
      final out = await c.push();
      expect(out.failure, SyncFailure.network);
      expect((await store.getOutbox('a'))!.status, OutboxStatus.pending);
    });

    test('5xx giữ Pending; 401 báo auth', () async {
      final store = InMemoryLocalStore();
      await store.insertOutbox(_item('a'));
      var code = 503;
      final c = _client(store, (_) async => _json({}, code));
      expect((await c.push()).failure, SyncFailure.network);
      code = 401;
      expect((await c.push()).failure, SyncFailure.auth);
      expect((await store.getOutbox('a'))!.status, OutboxStatus.pending);
    });

    test('push lặp không tạo bản ghi đôi ở local', () async {
      final store = InMemoryLocalStore();
      expect(await store.insertOutbox(_item('a')), isTrue);
      expect(await store.insertOutbox(_item('a')), isFalse);
      expect((await store.listOutbox()), hasLength(1));

      var calls = 0;
      final c = _client(store, (_) async {
        calls++;
        return _json({
          'results': [
            {'clientRequestId': 'a', 'status': calls == 1 ? 'Created' : 'Duplicate', 'serverId': 'S1'}
          ]
        });
      });
      await c.push();
      final second = await c.push(); // không còn Pending nên không gọi lại
      expect(calls, 1);
      expect(second.synced, 0);
      expect(await store.listOutbox(), hasLength(1));

      // Server trả Duplicate cho bản ghi đã có (gửi lại sau khi mất phản hồi) vẫn thành Synced.
      final store2 = InMemoryLocalStore();
      await store2.insertOutbox(_item('z'));
      final c2 = _client(store2, (_) async => _json({
            'results': [
              {'clientRequestId': 'z', 'status': 'Duplicate', 'serverId': 'S9'}
            ]
          }));
      final o = await c2.push();
      expect(o.duplicate, 1);
      expect((await store2.getOutbox('z'))!.status, OutboxStatus.synced);
      expect(await store2.listOutbox(), hasLength(1));
    });

    test('chia lô tối đa 200', () async {
      final store = InMemoryLocalStore();
      for (var i = 0; i < 450; i++) {
        await store.insertOutbox(_item('id$i', minute: 0).copyWith());
      }
      final sizes = <int>[];
      final c = _client(store, (req) async {
        final items = (jsonDecode(req.body)['items'] as List);
        sizes.add(items.length);
        return _json({
          'results': [
            for (final it in items) {'clientRequestId': it['clientRequestId'], 'status': 'Created', 'serverId': 'S'}
          ]
        });
      });
      final out = await c.push();
      expect(sizes, [200, 200, 50]);
      expect(out.created, 450);
      expect(await store.countByStatus(OutboxStatus.pending), 0);
    });

    test('server không xác nhận phiếu nào thì dừng, không lặp vô hạn', () async {
      final store = InMemoryLocalStore();
      await store.insertOutbox(_item('a'));
      final c = _client(store, (_) async => _json({'results': []}));
      final out = await c.push();
      expect(out.failure, SyncFailure.server);
      expect((await store.getOutbox('a'))!.status, OutboxStatus.pending);
    });
  });

  group('pull', () {
    test('nhiều trang + tombstone + lưu serverTime', () async {
      final store = InMemoryLocalStore();
      await store.upsertReference('farmers', [
        {'id': 'f-old', 'name': 'Sẽ bị xoá'}
      ]);
      final sinceSeen = <String?>[];
      final c = _client(store, (req) async {
        sinceSeen.add(req.url.queryParameters['since']);
        expect(req.url.queryParameters['take'], '500');
        if (req.url.queryParameters['since'] == null) {
          return _json({
            'serverTime': 'T1',
            'hasMore': true,
            'farmers': [
              {'id': 'f1', 'name': 'A', 'phone': '0901234567'}
            ],
            'products': [
              {'id': 'p1', 'name': 'Cà phê'}
            ],
            'units': [],
            'prices': [],
            'scales': [],
            'deleted': [],
          });
        }
        return _json({
          'serverTime': 'T2',
          'hasMore': false,
          'farmers': [
            {'id': 'f2', 'name': 'B'}
          ],
          'products': [],
          'units': [],
          'prices': [
            {'id': 'pr1', 'productId': 'p1', 'pricePerKg': 100000}
          ],
          'scales': [
            {'id': 's1', 'code': 'CAN-01'}
          ],
          'deleted': [
            {'type': 'Farmer', 'id': 'f-old'},
            {'type': 'Product', 'id': 'p1'},
          ],
        });
      });

      final out = await c.pull();
      expect(out.ok, isTrue);
      expect(out.pages, 2);
      expect(sinceSeen, [null, 'T1']);
      expect(await store.getLastPullServerTime(), 'T2');

      final farmers = await store.listReference('farmers');
      expect(farmers.map((e) => e['id']).toSet(), {'f1', 'f2'});
      expect(await store.listReference('products'), isEmpty); // tombstone p1
      expect(await store.listReference('prices'), hasLength(1));
      expect(await store.listReference('scales'), hasLength(1));
    });

    test('parse đủ các mảng theo hợp đồng, phân trang bằng nextSince', () async {
      final store = InMemoryLocalStore();
      final sinceSeen = <String?>[];
      final c = _client(store, (req) async {
        sinceSeen.add(req.url.queryParameters['since']);
        if (req.url.queryParameters['since'] == null) {
          return _json({
            'serverTime': '2026-12-30T01:00:00Z',
            'nextSince': '2026-12-30T00:30:00Z',
            'hasMore': true,
            'farmers': [
              {'id': 'f1', 'fullName': 'Nguyễn Văn A', 'maskedPhone': '090****123', 'isActive': true}
            ],
            'products': [
              {'id': 'p1', 'code': 'CF', 'name': 'Cà phê', 'unitOfMeasureId': 'u1', 'isActive': true}
            ],
            'units': [
              {'id': 'u1', 'code': 'KG', 'name': 'Kilogram', 'isActive': true}
            ],
            'prices': [
              {
                'id': 'pr1',
                'productId': 'p1',
                'effectiveDate': '2026-12-30',
                'sessionNo': 1,
                'grade': 'A',
                'unitPricePerKg': 100000,
                'version': 2,
                'publishedAt': '2026-12-30T00:00:00Z'
              }
            ],
            'scales': [
              {
                'id': 's1',
                'code': 'CAN-01',
                'name': 'Cân 1',
                'maxCapacityKg': 1000,
                'divisionKg': 0.5,
                'verificationExpiresAt': '2027-06-30',
                'isActive': true
              }
            ],
            'purchaseOrders': [
              {
                'id': 'po1',
                'orderNo': 'DH-001',
                'farmerId': 'f1',
                'productId': 'p1',
                'gardenId': null,
                'unitPrice': 95000,
                'status': 'Confirmed',
                'purchaseDate': '2026-12-30'
              },
              {
                'id': 'po2',
                'orderNo': 'DH-002',
                'farmerId': 'f1',
                'productId': 'p1',
                'unitPrice': 0,
                'status': 'Completed',
                'purchaseDate': '2026-12-29'
              }
            ],
            'deleted': [],
            'restrictedTypes': ['PriceBoardEntry'],
          });
        }
        return _json({
          'serverTime': '2026-12-30T01:00:05Z',
          'nextSince': '2026-12-30T01:00:05Z',
          'hasMore': false,
          'farmers': [],
          'products': [],
          'units': [],
          'prices': [],
          'scales': [],
          'purchaseOrders': [],
          'deleted': [
            {'type': 'PurchaseOrder', 'id': 'po2'}
          ],
          'restrictedTypes': [],
        });
      });

      final out = await c.pull();
      expect(out.ok, isTrue);
      expect(out.pages, 2);
      expect(sinceSeen, [null, '2026-12-30T00:30:00Z']);
      expect(await store.getLastPullServerTime(), '2026-12-30T01:00:05Z');

      final farmer = Farmer.fromJson((await store.listReference(ApiContract.tFarmers)).single);
      expect(farmer.fullName, 'Nguyễn Văn A');
      expect(farmer.maskedPhone, '090****123');
      final product = Product.fromJson((await store.listReference(ApiContract.tProducts)).single);
      expect(product.unitOfMeasureId, 'u1');
      expect(await store.listReference(ApiContract.tUnits), hasLength(1));
      final price = PricePoint.fromJson((await store.listReference(ApiContract.tPrices)).single);
      expect(price.unitPricePerKg, 100000);
      expect(price.effectiveDate, DateTime.utc(2026, 12, 30));
      final scale = Scale.fromJson((await store.listReference(ApiContract.tScales)).single);
      expect(scale.verificationExpiresAt, DateTime.utc(2027, 6, 30));
      // po2 bị tombstone, chỉ còn po1.
      final orders = (await store.listReference(ApiContract.tPurchaseOrders)).map(PurchaseOrder.fromJson).toList();
      expect(orders.map((o) => o.id), ['po1']);
      expect(orders.single.isOpenForNewTicket, isTrue);
      expect(out.restrictedTypes, isEmpty);
    });

    test('đơn Completed/Cancelled bị ẩn khỏi danh sách cân mới', () {
      PurchaseOrder po(String s) => PurchaseOrder.fromJson(
          {'id': s, 'orderNo': s, 'farmerId': 'f', 'productId': 'p', 'unitPrice': 1, 'status': s});
      expect(po('Draft').isOpenForNewTicket, isTrue);
      expect(po('Confirmed').isOpenForNewTicket, isTrue);
      expect(po('Completed').isOpenForNewTicket, isFalse);
      expect(po('Cancelled').isOpenForNewTicket, isFalse);
    });

    test('receipt: đọc escPosBase64 từ WeighingTicketReceiptDto, sai dạng thì null', () {
      final bytes = [0x1B, 0x40, 0x41, 0x0A];
      final ok = jsonEncode({
        'lines': ['PHIẾU CÂN', 'Tổng: 100 kg'],
        'escPosBase64': base64.encode(bytes),
        'ticketNo': 'PC-0001',
      });
      expect(SyncClient.decodeReceiptBody(ok), bytes);
      // Không còn đoán khoá khác hay nhận base64 trần.
      expect(SyncClient.decodeReceiptBody(jsonEncode({'content': base64.encode(bytes)})), isNull);
      expect(SyncClient.decodeReceiptBody(jsonEncode({'data': base64.encode(bytes)})), isNull);
      expect(SyncClient.decodeReceiptBody(base64.encode(bytes)), isNull);
      expect(SyncClient.decodeReceiptBody(jsonEncode(base64.encode(bytes))), isNull);
      expect(SyncClient.decodeReceiptBody(jsonEncode({'lines': [], 'escPosBase64': ''})), isNull);
      expect(SyncClient.decodeReceiptBody(jsonEncode({'escPosBase64': '%%%'})), isNull);
    });

    test('fetchReceipt gọi đúng đường dẫn và tham số', () async {
      final store = InMemoryLocalStore();
      late Uri seen;
      final c = _client(store, (req) async {
        seen = req.url;
        return _json({'lines': [], 'escPosBase64': base64.encode([1, 2, 3])});
      });
      final b = await c.fetchReceipt('S1', width: 80, noDiacritics: true);
      expect(b, [1, 2, 3]);
      expect(seen.path, '/api/app/weighing-tickets/S1/receipt');
      expect(seen.queryParameters, {'width': '80', 'charset': 'NoDiacritics'});
    });

    test('lỗi giữa chừng không mất serverTime của trang đã áp', () async {
      final store = InMemoryLocalStore();
      var n = 0;
      final c = _client(store, (req) async {
        n++;
        if (n == 1) {
          return _json({
            'serverTime': 'T1',
            'hasMore': true,
            'farmers': [
              {'id': 'f1', 'name': 'A'}
            ],
          });
        }
        throw http.ClientException('offline');
      });
      final out = await c.pull();
      expect(out.failure, SyncFailure.network);
      expect(await store.getLastPullServerTime(), 'T1');
      expect(await store.listReference('farmers'), hasLength(1));
    });
  });

  group('runner', () {
    test('lùi thời gian khi lỗi liên tiếp, tối đa 10 phút', () {
      expect(SyncRunner.backoff(0), Duration.zero);
      expect(SyncRunner.backoff(1), const Duration(seconds: 30));
      expect(SyncRunner.backoff(2), const Duration(seconds: 60));
      expect(SyncRunner.backoff(3), const Duration(seconds: 120));
      expect(SyncRunner.backoff(20), const Duration(minutes: 10));
    });

    test('lỗi mạng tăng bộ đếm, thành công đặt lại', () async {
      final store = InMemoryLocalStore();
      await store.insertOutbox(_item('a'));
      var offline = true;
      final c = _client(store, (req) async {
        if (offline) throw http.ClientException('offline');
        if (req.url.path.endsWith('push')) {
          return _json({
            'results': [
              {'clientRequestId': 'a', 'status': 'Created', 'serverId': 'S'}
            ]
          });
        }
        return _json({'serverTime': 'T', 'hasMore': false});
      });
      final r = SyncRunner(c);
      final rep = await r.run();
      expect(rep!.shouldRetry, isTrue);
      expect(r.consecutiveFailures, 1);
      offline = false;
      final rep2 = await r.run();
      expect(rep2!.ok, isTrue);
      expect(r.consecutiveFailures, 0);
      expect((await store.getOutbox('a'))!.status, OutboxStatus.synced);
    });
  });
}
