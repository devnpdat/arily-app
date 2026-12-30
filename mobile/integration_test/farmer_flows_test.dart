// Test tự động chạy trên máy thật (iPhone / Android). Cách chạy: xem integration_test/README.md.
// Backend được thay bằng HTTP server giả chạy ngay trong app (127.0.0.1), nên không cần
// mạng LAN, Postgres hay tài khoản thật. App, giao diện, tầng HTTP và luồng đồng bộ là thật.
// Dữ liệu đều là dữ liệu giả, không có SĐT / tên người thật.
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/main.dart';
import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:integration_test/integration_test.dart';
import 'package:provider/provider.dart';
import 'package:shared_preferences/shared_preferences.dart';

const _user = 'thuonglai01';
const _pass = 'matkhau-dung';
const _farmerName = 'Nông dân Thử';
const _orderNo = 'DM-0001';
const _receiptBytes = [0x1b, 0x40, 0x41, 0x52, 0x49, 0x4c, 0x59, 0x0a];

/// Backend giả: token, pull, push, receipt. Ghi lại mọi phiếu nhận được để kiểm tra.
class FakeBackend {
  late HttpServer _server;
  final pushed = <Map<String, dynamic>>[];
  bool pushDown = false; // true → push trả 503 (giả mất mạng / máy chủ lỗi)
  int pullCalls = 0;
  final requests = <String>[]; // "METHOD path" — để chẩn đoán khi test fail

  String get baseUrl => 'http://${_server.address.address}:${_server.port}/';

  Future<void> start() async {
    _server = await HttpServer.bind(InternetAddress.loopbackIPv4, 0);
    _server.listen(_handle);
  }

  Future<void> stop() => _server.close(force: true);

  Future<void> _json(HttpRequest r, int status, Object body) async {
    r.response.statusCode = status;
    r.response.headers.contentType = ContentType.json;
    r.response.write(jsonEncode(body));
    await r.response.close();
  }

  Future<void> _handle(HttpRequest r) async {
    final path = r.uri.path;
    requests.add('${r.method} $path');
    if (r.method == 'POST' && path == '/connect/token') {
      final form = Uri.splitQueryString(await utf8.decodeStream(r));
      final ok = form['client_id'] == 'Arily_Mobile' &&
          ((form['grant_type'] == 'password' && form['username'] == _user && form['password'] == _pass) ||
              form['grant_type'] == 'refresh_token');
      return ok
          ? _json(r, 200, {'access_token': 'tok-test', 'refresh_token': 'ref-test', 'token_type': 'Bearer'})
          : _json(r, 400, {'error': 'invalid_grant'});
    }
    if (r.headers.value('authorization') != 'Bearer tok-test') {
      return _json(r, 401, {'error': 'unauthorized'});
    }
    if (r.method == 'GET' && path == '/api/app/sync/pull') {
      pullCalls++;
      return _json(r, 200, {
        'serverTime': '2026-12-30T01:00:00Z',
        'hasMore': false,
        'nonCashThresholdVnd': 5000000,
        'farmers': [
          {'id': 'f1', 'fullName': _farmerName, 'maskedPhone': '09******00', 'isActive': true},
        ],
        'products': [
          {'id': 'p1', 'code': 'CF', 'name': 'Cà phê nhân', 'isActive': true},
        ],
        'units': <Object>[],
        'prices': <Object>[],
        'scales': [
          {'id': 's1', 'code': 'CAN-01', 'name': 'Cân bàn 1', 'isActive': true},
        ],
        'purchaseOrders': [
          {
            'id': 'po1',
            'orderNo': _orderNo,
            'farmerId': 'f1',
            'productId': 'p1',
            'unitPrice': 100000,
            'status': 'Confirmed',
            'purchaseDate': '2026-12-30',
          },
        ],
        'deleted': <Object>[],
        'restrictedTypes': <Object>[],
      });
    }
    if (r.method == 'POST' && path == '/api/app/sync/push') {
      if (pushDown) return _json(r, 503, {'error': 'down'});
      final body = jsonDecode(await utf8.decodeStream(r)) as Map<String, dynamic>;
      final results = <Map<String, dynamic>>[];
      for (final i in (body['items'] as List).cast<Map<String, dynamic>>()) {
        pushed.add(i);
        results.add({
          'clientRequestId': i['clientRequestId'],
          'status': 'Created',
          'serverId': 'srv-${pushed.length}',
        });
      }
      return _json(r, 200, {'results': results});
    }
    if (r.method == 'GET' && path.startsWith('/api/app/weighing-tickets/') && path.endsWith('/receipt')) {
      return _json(r, 200, {'lines': <Object>[], 'escPosBase64': base64.encode(_receiptBytes)});
    }
    return _json(r, 404, {'error': 'not found'});
  }
}

/// Token giữ trong bộ nhớ, không đụng Keychain của máy thật.
class MemoryTokenStore implements TokenStore {
  final _m = <String, String>{};
  @override
  Future<String?> read(String key) async => _m[key];
  @override
  Future<void> write(String key, String value) async => _m[key] = value;
  @override
  Future<void> delete(String key) async => _m.remove(key);
}

FakeBackend? _currentBackend;

class Harness {
  Harness(this.backend, this.state, this.printer);
  final FakeBackend backend;
  final AppState state;
  final FakeReceiptPrinter printer;
}

/// Dựng app giống main() nhưng trỏ tới backend giả, kho cục bộ in-memory, máy in giả.
Future<Harness> _launch(WidgetTester tester) async {
  final backend = FakeBackend();
  await backend.start();
  _currentBackend = backend;
  final prefs = await SharedPreferences.getInstance();
  await prefs.clear();
  final httpClient = http.Client();
  final store = InMemoryLocalStore();
  final auth = AuthService(prefs, MemoryTokenStore(), httpClient);
  await auth.init();
  final client = SyncClient(
    baseUrlProvider: () => auth.baseUrl ?? 'http://localhost/',
    httpClient: httpClient,
    store: store,
    tokenProvider: auth.tokenProvider,
  );
  final printer = FakeReceiptPrinter();
  final state = AppState(
    store: store,
    auth: auth,
    runner: SyncRunner(client, refreshToken: auth.refresh),
    printer: printer,
  );
  await state.init();
  addTearDown(() async {
    state.dispose();
    httpClient.close();
    await backend.stop();
  });
  await tester.pumpWidget(ChangeNotifierProvider<AppState>.value(value: state, child: const ArilyApp()));
  await tester.pump();
  return Harness(backend, state, printer);
}

/// Bơm khung hình tới khi [finder] xuất hiện (I/O thật nên không dùng pumpAndSettle).
Future<void> _waitFor(WidgetTester tester, Finder finder, {int seconds = 15}) async {
  final end = DateTime.now().add(Duration(seconds: seconds));
  while (DateTime.now().isBefore(end)) {
    await tester.pump(const Duration(milliseconds: 200));
    if (finder.evaluate().isNotEmpty) return;
  }
  final texts = find.byType(Text).evaluate().map((e) => (e.widget as Text).data).whereType<String>().toList();
  fail('Hết ${seconds}s mà không thấy: $finder\nĐang hiện: $texts\nBackend nhận: ${_currentBackend?.requests}');
}

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pump(const Duration(milliseconds: 300));
  await tester.tap(finder);
  await tester.pump(const Duration(milliseconds: 300));
}

Future<void> _type(WidgetTester tester, String label, String text) async {
  // Gán thẳng vào controller + gọi onChanged như khi người dùng gõ. Không dùng enterText vì trên
  // máy thật (chạy qua XCTest) bàn phím giả không phải lúc nào cũng nhận đúng ô đang focus.
  final f = find.widgetWithText(TextField, label);
  await tester.ensureVisible(f);
  final field = tester.widget<TextField>(f);
  field.controller!.text = text;
  field.onChanged?.call(text);
  await tester.pump(const Duration(milliseconds: 200));
}

void _hideKeyboard() => FocusManager.instance.primaryFocus?.unfocus();

Future<void> _login(WidgetTester tester, Harness h, {String password = _pass}) async {
  await _type(tester, 'Địa chỉ máy chủ', h.backend.baseUrl);
  await _type(tester, 'Tài khoản', _user);
  await _type(tester, 'Mật khẩu', password);
  _hideKeyboard();
  await _tap(tester, find.widgetWithText(FilledButton, 'Đăng nhập'));
}

Future<void> _loginAndSync(WidgetTester tester, Harness h) async {
  await _login(tester, h);
  await _waitFor(tester, find.text('Phiếu cân'));
  // Đăng nhập xong app tự đồng bộ: chờ kéo được đơn mua về máy.
  final end = DateTime.now().add(const Duration(seconds: 15));
  while (h.state.openOrders.isEmpty && DateTime.now().isBefore(end)) {
    await tester.pump(const Duration(milliseconds: 200));
  }
  expect(h.state.openOrders.map((o) => o.orderNo), [_orderNo]);
  await _waitFor(tester, find.text('Đồng bộ ngay'));
}

Future<void> _pickOrder(WidgetTester tester) async {
  await _tap(tester, find.byType(DropdownButtonFormField<String>).first);
  await _tap(tester, find.textContaining(_orderNo).last);
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('Đăng nhập sai mật khẩu báo lỗi dễ hiểu, đúng thì vào màn Phiếu cân', (tester) async {
    final h = await _launch(tester);
    expect(find.text('Đăng nhập Arily'), findsOneWidget);

    await _login(tester, h, password: 'sai');
    await _waitFor(tester, find.text('Sai tài khoản hoặc mật khẩu'));
    expect(h.state.loggedIn, isFalse);

    await _type(tester, 'Mật khẩu', _pass);
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Đăng nhập'));
    await _waitFor(tester, find.text('Phiếu cân'));
    await _waitFor(tester, find.text('Chưa có phiếu nào'));
    expect(h.backend.pullCalls, greaterThan(0));

    await _tap(tester, find.byTooltip('Đăng xuất'));
    await _waitFor(tester, find.text('Đăng nhập Arily'));
  });

  testWidgets('Cân phiếu theo yến: kiểm lỗi nhập, tính tịnh, đồng bộ đúng kg, in phiếu', (tester) async {
    final h = await _launch(tester);
    await _loginAndSync(tester, h);

    await _tap(tester, find.text('Phiếu mới'));
    await _waitFor(tester, find.text('Phiếu cân mới'));

    // Chưa chọn đơn → báo lỗi.
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu phiếu'));
    expect(find.text('Chọn đơn mua'), findsWidgets);

    await _pickOrder(tester);
    await _tap(tester, find.text('yến'));

    // Bì lớn hơn cân tổng → báo lỗi.
    await _type(tester, 'Cân tổng (yến)', '5');
    await _type(tester, 'Bì (yến)', '6');
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu phiếu'));
    expect(find.text('Bì phải nhỏ hơn cân tổng'), findsOneWidget);

    // Nhập kiểu nông dân hay gõ: dấu phẩy thập phân.
    await _type(tester, 'Cân tổng (yến)', '12,5');
    await _type(tester, 'Bì (yến)', '0,5');
    _hideKeyboard();
    expect(find.textContaining('Cân tịnh:'), findsOneWidget);
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu phiếu'));

    await _waitFor(tester, find.text('Chi tiết phiếu'));
    await _waitFor(tester, find.text('Trạng thái: Đã gửi'));

    // Server nhận đúng 1 phiếu, quy đổi yến → kg: 12,5 yến = 125 kg, bì 0,5 yến = 5 kg.
    expect(h.backend.pushed, hasLength(1));
    final payload = h.backend.pushed.single['payload'] as Map<String, dynamic>;
    expect(h.backend.pushed.single['type'], 'WeighingTicket');
    expect(payload['purchaseOrderId'], 'po1');
    expect(payload['inputUnit'], 'Yen');
    expect((payload['grossWeightKg'] as num).toDouble(), 125);
    expect((payload['tareWeightKg'] as num).toDouble(), 5);

    // In phiếu: phiếu đã đồng bộ lấy bản in từ server, gửi tới máy in.
    await _tap(tester, find.text('In phiếu'));
    await _waitFor(tester, find.text('Đã gửi lệnh in'));
    expect(h.printer.jobs, hasLength(1));
    expect(h.printer.jobs.single, Uint8List.fromList(_receiptBytes));

    // Quay lại danh sách: phiếu hiện tên nông dân, trạng thái Đã gửi.
    await tester.pageBack();
    await _waitFor(tester, find.textContaining(_farmerName));
    expect(find.text('Đã gửi'), findsOneWidget);
  });

  testWidgets('Máy chủ lỗi: phiếu vẫn lưu trên máy, có mạng lại bấm Đồng bộ thì gửi lên', (tester) async {
    final h = await _launch(tester);
    await _loginAndSync(tester, h);
    h.backend.pushDown = true;

    await _tap(tester, find.text('Phiếu mới'));
    await _waitFor(tester, find.text('Phiếu cân mới'));
    await _pickOrder(tester);
    await _type(tester, 'Cân tổng (kg)', '80');
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu phiếu'));
    await _waitFor(tester, find.text('Chi tiết phiếu'));
    await tester.pump(const Duration(seconds: 2));
    expect(find.text('Trạng thái: Chưa gửi'), findsOneWidget);

    // In được ngay cả khi chưa gửi (dựng phiếu cục bộ).
    await _tap(tester, find.text('In phiếu'));
    await _waitFor(tester, find.text('Đã gửi lệnh in'));
    expect(h.printer.jobs, hasLength(1));

    await tester.pageBack();
    await _waitFor(tester, find.textContaining('1 phiếu chưa gửi'));
    expect(find.text('Chưa gửi'), findsOneWidget);
    expect(h.backend.pushed, isEmpty);

    h.backend.pushDown = false;
    await _waitFor(tester, find.text('Đồng bộ ngay'));
    await _tap(tester, find.text('Đồng bộ ngay'));
    await _waitFor(tester, find.text('Đã gửi'));
    expect(h.backend.pushed, hasLength(1));
    expect(find.textContaining('phiếu chưa gửi'), findsNothing);
  });

  testWidgets('Tạm ứng: số lẻ bị chặn, tiền mặt vượt ngưỡng phải xác nhận, đồng bộ lên', (tester) async {
    final h = await _launch(tester);
    await _loginAndSync(tester, h);

    await _tap(tester, find.byTooltip('Tạm ứng'));
    await _waitFor(tester, find.text('Chưa có tạm ứng nào'));
    await _tap(tester, find.text('Tạm ứng mới'));
    await _waitFor(tester, find.text('Lưu tạm ứng'));

    await _pickOrder(tester);
    await _type(tester, 'Số tiền (đồng)', '1500,5');
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu tạm ứng'));
    expect(find.text('Số tiền phải là số nguyên đồng, không nhập số lẻ'), findsOneWidget);

    // 6 triệu tiền mặt > ngưỡng 5 triệu → hỏi lại; bấm "Sửa lại" thì chưa lưu.
    await _type(tester, 'Số tiền (đồng)', '6.000.000');
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu tạm ứng'));
    await _waitFor(tester, find.text('Vẫn lưu'));
    await _tap(tester, find.text('Sửa lại'));
    expect(h.state.advances, isEmpty);

    await _type(tester, 'Số tiền (đồng)', '2.000.000');
    _hideKeyboard();
    await _tap(tester, find.widgetWithText(FilledButton, 'Lưu tạm ứng'));
    await _waitFor(tester, find.textContaining(_farmerName));

    final end = DateTime.now().add(const Duration(seconds: 15));
    while (h.backend.pushed.isEmpty && DateTime.now().isBefore(end)) {
      await tester.pump(const Duration(milliseconds: 200));
    }
    expect(h.backend.pushed, hasLength(1));
    final p = h.backend.pushed.single;
    expect(p['type'], 'PurchaseAdvance');
    expect((p['payload'] as Map)['amount'], 2000000);
    expect((p['payload'] as Map)['paymentMethod'], 'Cash');
    expect((p['payload'] as Map)['farmerId'], 'f1');
  });
}
