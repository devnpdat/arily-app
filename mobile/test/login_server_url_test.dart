import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/server_config.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:arily_mobile/ui/login_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:provider/provider.dart';
import 'package:shared_preferences/shared_preferences.dart';

const _def = 'https://default.test/';

Future<({AuthService auth, AppState state, List<Uri> calls})> _setup(Map<String, Object> prefsInit) async {
  SharedPreferences.setMockInitialValues(prefsInit);
  final prefs = await SharedPreferences.getInstance();
  final calls = <Uri>[];
  final mock = MockClient((req) async {
    calls.add(req.url);
    return http.Response('{"access_token":"t","refresh_token":"r"}', 200,
        headers: {'content-type': 'application/json'});
  });
  final auth = AuthService(prefs, InMemoryTokenStore(), mock, defaultBaseUrl: _def);
  await auth.init();
  final store = InMemoryLocalStore();
  final client = SyncClient(
    baseUrlProvider: () => auth.baseUrl,
    httpClient: mock,
    store: store,
    tokenProvider: auth.tokenProvider,
  );
  final state = AppState(
    store: store,
    auth: auth,
    runner: SyncRunner(client),
    printer: FakeReceiptPrinter(),
  );
  return (auth: auth, state: state, calls: calls);
}

Widget _app(AppState s) => ChangeNotifierProvider<AppState>.value(
      value: s,
      child: const MaterialApp(home: LoginScreen()),
    );

void main() {
  test('ServerConfig.resolveDefault: debug rỗng thì dùng dev local', () {
    expect(ServerConfig.resolveDefault('', isRelease: false), ServerConfig.devDefault);
    expect(ServerConfig.resolveDefault('  ', isRelease: false), ServerConfig.devDefault);
    expect(ServerConfig.resolveDefault('https://x.test/', isRelease: false), 'https://x.test/');
  });

  test('ServerConfig.resolveDefault: release thiếu dart-define thì null, không rơi về localhost', () {
    expect(ServerConfig.resolveDefault('', isRelease: true), isNull);
    expect(ServerConfig.resolveDefault('  ', isRelease: true), isNull);
    expect(ServerConfig.resolveDefault('https://x.test/', isRelease: true), 'https://x.test/');
  });

  testWidgets('mặc định không thấy ô URL; mở Nâng cao thì thấy', (tester) async {
    final h = await _setup({});
    await tester.pumpWidget(_app(h.state));
    expect(find.text('Tài khoản'), findsOneWidget);
    expect(find.text('Mật khẩu'), findsOneWidget);
    expect(find.text('Địa chỉ máy chủ'), findsNothing);

    await tester.tap(find.text('Nâng cao'));
    await tester.pumpAndSettle();
    expect(find.text('Địa chỉ máy chủ'), findsOneWidget);
    expect(find.text('Dùng mặc định'), findsOneWidget);
    expect(find.widgetWithText(TextField, _def), findsOneWidget);
  });

  testWidgets('đăng nhập không đụng Nâng cao: dùng mặc định và không lưu baseUrl', (tester) async {
    final h = await _setup({});
    await tester.pumpWidget(_app(h.state));
    await tester.enterText(find.widgetWithText(TextField, 'Tài khoản'), 'u');
    await tester.enterText(find.widgetWithText(TextField, 'Mật khẩu'), 'p');
    await tester.tap(find.widgetWithText(FilledButton, 'Đăng nhập'));
    await tester.pumpAndSettle();
    expect(h.calls.first.host, 'default.test');
    expect(h.auth.savedBaseUrl, isNull);
    expect(h.auth.baseUrl, _def);
  });

  testWidgets('URL tuỳ chỉnh được lưu và dùng; ưu tiên hơn mặc định', (tester) async {
    final h = await _setup({});
    await tester.pumpWidget(_app(h.state));
    await tester.tap(find.text('Nâng cao'));
    await tester.pumpAndSettle();
    await tester.enterText(find.widgetWithText(TextField, 'Địa chỉ máy chủ'), 'https://custom.test/');
    await tester.enterText(find.widgetWithText(TextField, 'Tài khoản'), 'u');
    await tester.enterText(find.widgetWithText(TextField, 'Mật khẩu'), 'p');
    await tester.ensureVisible(find.widgetWithText(FilledButton, 'Đăng nhập'));
    await tester.tap(find.widgetWithText(FilledButton, 'Đăng nhập'));
    await tester.pumpAndSettle();
    expect(h.calls.first.host, 'custom.test');
    expect(h.auth.savedBaseUrl, 'https://custom.test/');
    expect(h.auth.baseUrl, 'https://custom.test/');
  });

  testWidgets('"Dùng mặc định" xoá URL đã lưu', (tester) async {
    final h = await _setup({'baseUrl': 'https://custom.test/'});
    await tester.pumpWidget(_app(h.state));
    await tester.tap(find.text('Nâng cao'));
    await tester.pumpAndSettle();
    expect(find.widgetWithText(TextField, 'https://custom.test/'), findsOneWidget);
    await tester.tap(find.text('Dùng mặc định'));
    await tester.pumpAndSettle();
    expect(h.auth.savedBaseUrl, isNull);
    expect(h.auth.baseUrl, _def);
    expect(find.widgetWithText(TextField, _def), findsOneWidget);
  });
}
