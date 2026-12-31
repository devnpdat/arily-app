import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../state/app_state.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _url = TextEditingController();
  final _user = TextEditingController();
  final _pass = TextEditingController();
  bool _busy = false;
  String? _error;
  late final bool _needUrl;

  @override
  void initState() {
    super.initState();
    _url.text = context.read<AppState>().auth.baseUrl;
    _needUrl = _url.text.isEmpty;
    _user.text = context.read<AppState>().auth.userName ?? '';
  }

  @override
  void dispose() {
    _url.dispose();
    _user.dispose();
    _pass.dispose();
    super.dispose();
  }

  Future<void> _useDefault() async {
    final auth = context.read<AppState>().auth;
    await auth.resetBaseUrl();
    if (mounted) setState(() => _url.text = auth.defaultBaseUrl ?? '');
  }

  Future<void> _submit() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<AppState>().login(_url.text.trim(), _user.text.trim(), _pass.text);
    } catch (e) {
      if (mounted) setState(() => _error = e.toString());
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Đăng nhập Arily')),
      body: ListView(
        padding: const EdgeInsets.all(20),
        children: [
          TextField(controller: _user, decoration: const InputDecoration(labelText: 'Tài khoản')),
          const SizedBox(height: 16),
          TextField(
            controller: _pass,
            obscureText: true,
            decoration: const InputDecoration(labelText: 'Mật khẩu'),
          ),
          const SizedBox(height: 8),
          ExpansionTile(
            title: const Text('Nâng cao'),
            // Bản build không có địa chỉ mặc định: mở sẵn để người dùng nhập.
            initiallyExpanded: _needUrl,
            tilePadding: EdgeInsets.zero,
            childrenPadding: const EdgeInsets.only(bottom: 8),
            children: [
              TextField(
                controller: _url,
                keyboardType: TextInputType.url,
                decoration: InputDecoration(
                  labelText: 'Địa chỉ máy chủ',
                  hintText: 'https://...',
                  helperText: _needUrl ? 'Cần nhập địa chỉ máy chủ (https) để đăng nhập' : null,
                ),
              ),
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton(onPressed: _useDefault, child: const Text('Dùng mặc định')),
              ),
            ],
          ),
          const SizedBox(height: 8),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 16),
              child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 18)),
            ),
          FilledButton(
            onPressed: _busy ? null : _submit,
            child: Text(_busy ? 'Đang đăng nhập...' : 'Đăng nhập'),
          ),
        ],
      ),
    );
  }
}
