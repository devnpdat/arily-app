import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../receipt/receipt_printer.dart';
import '../state/app_state.dart';

/// Chọn máy in từ danh sách đã ghép đôi trong cài đặt Bluetooth của điện thoại.
class PrinterSelectScreen extends StatefulWidget {
  const PrinterSelectScreen({super.key});

  @override
  State<PrinterSelectScreen> createState() => _PrinterSelectScreenState();
}

class _PrinterSelectScreenState extends State<PrinterSelectScreen> {
  List<PairedPrinter>? _devices;
  String? _error;

  BluetoothThermalReceiptPrinter? get _printer {
    final p = context.read<AppState>().printer;
    return p is BluetoothThermalReceiptPrinter ? p : null;
  }

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
  }

  Future<void> _load() async {
    final p = _printer;
    if (p == null) {
      setState(() => _error = 'Thiết bị này không hỗ trợ in Bluetooth');
      return;
    }
    setState(() {
      _devices = null;
      _error = null;
    });
    try {
      final list = await p.listPaired();
      if (!mounted) return;
      setState(() => _devices = list);
    } on PrinterException catch (e) {
      if (!mounted) return;
      setState(() => _error = e.message);
    }
  }

  Future<void> _choose(PairedPrinter d) async {
    final p = _printer;
    if (p == null) return;
    await p.selection.save(mac: d.mac, name: d.name);
    if (!mounted) return;
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final selectedMac = _printer?.selection.selectedMac;
    return Scaffold(
      appBar: AppBar(title: const Text('Chọn máy in')),
      body: Builder(builder: (_) {
        if (_error != null) {
          return Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              children: [
                Text(_error!, style: TextStyle(fontSize: 20, color: Theme.of(context).colorScheme.error)),
                const SizedBox(height: 16),
                OutlinedButton(onPressed: _load, child: const Text('Thử lại')),
              ],
            ),
          );
        }
        final devices = _devices;
        if (devices == null) return const Center(child: CircularProgressIndicator());
        if (devices.isEmpty) {
          return const Padding(
            padding: EdgeInsets.all(16),
            child: Text(
              'Chưa có máy in nào được ghép đôi. Vào Cài đặt > Bluetooth của điện thoại, ghép đôi máy in rồi quay lại.',
              style: TextStyle(fontSize: 20),
            ),
          );
        }
        return ListView.separated(
          padding: const EdgeInsets.all(12),
          itemCount: devices.length,
          separatorBuilder: (_, _) => const SizedBox(height: 8),
          itemBuilder: (_, i) {
            final d = devices[i];
            return Card(
              child: ListTile(
                contentPadding: const EdgeInsets.all(14),
                leading: Icon(
                  d.mac == selectedMac ? Icons.check_circle : Icons.print,
                  size: 32,
                  color: d.mac == selectedMac ? Colors.green.shade800 : null,
                ),
                title: Text(d.name, style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                onTap: () => _choose(d),
              ),
            );
          },
        );
      }),
    );
  }
}
