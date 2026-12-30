import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;
import 'package:provider/provider.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'auth/auth_service.dart';
import 'auth/token_store.dart';
import 'data/local_db.dart';
import 'receipt/receipt_printer.dart';
import 'state/app_state.dart';
import 'sync/sync_client.dart';
import 'sync/sync_runner.dart';
import 'ui/login_screen.dart';
import 'ui/theme.dart';
import 'ui/ticket_list_screen.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final prefs = await SharedPreferences.getInstance();
  final store = await SqliteLocalStore.open();
  final httpClient = http.Client();
  final auth = AuthService(prefs, SecureTokenStore(), httpClient);
  await auth.init();
  final client = SyncClient(
    // Địa chỉ máy chủ đọc lại mỗi lần gọi, vì người dùng nhập lúc đăng nhập.
    baseUrlProvider: () => auth.baseUrl ?? 'http://localhost/',
    httpClient: httpClient,
    store: store,
    tokenProvider: auth.tokenProvider,
  );
  final state = AppState(
    store: store,
    auth: auth,
    runner: SyncRunner(client, refreshToken: auth.refresh),
    printer: BluetoothThermalReceiptPrinter(
      gateway: PluginBluetoothGateway(),
      selection: PrefsPrinterSelectionStore(prefs),
    ),
  );
  await state.init();
  runApp(ChangeNotifierProvider<AppState>.value(value: state, child: const ArilyApp()));
}

class ArilyApp extends StatelessWidget {
  const ArilyApp({super.key});

  @override
  Widget build(BuildContext context) {
    final loggedIn = context.select<AppState, bool>((s) => s.loggedIn);
    return MaterialApp(
      title: 'Arily Thương lái',
      debugShowCheckedModeBanner: false,
      theme: buildTheme(),
      home: loggedIn ? const TicketListScreen() : const LoginScreen(),
    );
  }
}
