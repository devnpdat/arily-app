import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  test('InMemoryTokenStore đọc, ghi, xoá', () async {
    final s = InMemoryTokenStore();
    expect(await s.read('k'), isNull);
    await s.write('k', 'v');
    expect(await s.read('k'), 'v');
    await s.write('k', 'v2');
    expect(await s.read('k'), 'v2');
    await s.delete('k');
    expect(await s.read('k'), isNull);
  });

  group('AuthService.init migration', () {
    test('chuyển token cũ từ prefs sang secure store rồi xoá khỏi prefs', () async {
      SharedPreferences.setMockInitialValues({
        'baseUrl': 'https://x.test',
        'accessToken': 'old-access',
        'refreshToken': 'old-refresh',
      });
      final prefs = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      final auth = AuthService(prefs, tokens, MockClient((_) async => http.Response('', 500)));
      await auth.init();

      expect(await tokens.read('accessToken'), 'old-access');
      expect(await tokens.read('refreshToken'), 'old-refresh');
      expect(prefs.containsKey('accessToken'), isFalse);
      expect(prefs.containsKey('refreshToken'), isFalse);
      expect(prefs.getString('baseUrl'), 'https://x.test');
      expect(auth.isLoggedIn, isTrue);
      expect(auth.accessToken, 'old-access');
    });

    test('chạy lần hai không đổi gì, không ghi đè token secure bằng giá trị cũ', () async {
      SharedPreferences.setMockInitialValues({'baseUrl': 'https://x.test'});
      final prefs = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      await tokens.write('accessToken', 'new');
      final auth = AuthService(prefs, tokens, MockClient((_) async => http.Response('', 500)));
      await auth.init();
      await auth.init();
      expect(auth.accessToken, 'new');
      expect(prefs.containsKey('accessToken'), isFalse);
    });

    test('secure store đã có token thì token cũ trong prefs không ghi đè nhưng vẫn bị xoá', () async {
      SharedPreferences.setMockInitialValues({'accessToken': 'old'});
      final prefs = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      await tokens.write('accessToken', 'newer');
      final auth = AuthService(prefs, tokens, MockClient((_) async => http.Response('', 500)));
      await auth.init();
      expect(await tokens.read('accessToken'), 'newer');
      expect(prefs.containsKey('accessToken'), isFalse);
    });
  });

  group('AuthService lưu token vào TokenStore', () {
    test('login ghi vào store, không ghi vào prefs; logout xoá', () async {
      SharedPreferences.setMockInitialValues({});
      final prefs = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      final client = MockClient((_) async =>
          http.Response('{"access_token":"a1","refresh_token":"r1"}', 200, headers: {'content-type': 'application/json'}));
      final auth = AuthService(prefs, tokens, client);
      await auth.init();
      await auth.login(baseUrl: 'https://x.test', userName: 'u', password: 'p');

      expect(await tokens.read('accessToken'), 'a1');
      expect(await tokens.read('refreshToken'), 'r1');
      expect(prefs.containsKey('accessToken'), isFalse);
      expect(prefs.containsKey('refreshToken'), isFalse);
      expect(auth.isLoggedIn, isTrue);

      await auth.logout();
      expect(await tokens.read('accessToken'), isNull);
      expect(await tokens.read('refreshToken'), isNull);
      expect(auth.isLoggedIn, isFalse);
      expect(prefs.getString('baseUrl'), 'https://x.test');
    });

    test('địa chỉ máy chủ thiếu host / sai scheme: báo tiếng Việt, không gọi mạng', () async {
      SharedPreferences.setMockInitialValues({});
      final prefs = await SharedPreferences.getInstance();
      var calls = 0;
      final auth = AuthService(prefs, InMemoryTokenStore(), MockClient((_) async {
        calls++;
        return http.Response('', 500);
      }));
      await auth.init();
      for (final url in ['https://', '', 'arily.vn', 'ftp://x.test']) {
        await expectLater(
          auth.login(baseUrl: url, userName: 'u', password: 'p'),
          throwsA(isA<AuthException>().having((e) => e.message, 'message', contains('Địa chỉ máy chủ chưa đúng'))),
        );
      }
      expect(calls, 0);
      expect(auth.isLoggedIn, isFalse);
    });
  });
}
