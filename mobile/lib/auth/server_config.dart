import 'package:flutter/foundation.dart';

/// Địa chỉ máy chủ mặc định, cài lúc build bằng `--dart-define=ARILY_API_BASE_URL=...`.
///
/// Thứ tự ưu tiên khi dùng: URL người dùng đã lưu (Nâng cao) > dart-define > [devDefault] (chỉ bản debug).
/// Bản release thiếu dart-define thì không có mặc định: màn đăng nhập bắt nhập địa chỉ máy chủ.
class ServerConfig {
  const ServerConfig._();

  /// Mặc định khi chạy debug/profile không truyền dart-define (máy local).
  static const devDefault = 'http://localhost/';

  /// Giá trị build prod. TODO: thay bằng domain thật khi có; hiện chỉ là placeholder.
  static const prodPlaceholder = 'https://api.arily.vn/';

  /// Giá trị `--dart-define=ARILY_API_BASE_URL` lúc build (rỗng nếu không truyền).
  static const defineValue = String.fromEnvironment('ARILY_API_BASE_URL');

  /// URL mặc định của bản build này; null = bản release build thiếu dart-define.
  static String? get defaultBaseUrl => resolveDefault(defineValue, isRelease: kReleaseMode);

  /// Tách riêng để test (String.fromEnvironment và kReleaseMode là hằng lúc biên dịch).
  /// Release không bao giờ rơi về localhost.
  static String? resolveDefault(String defineValue, {required bool isRelease}) {
    final v = defineValue.trim();
    if (v.isNotEmpty) return v;
    return isRelease ? null : devDefault;
  }
}
