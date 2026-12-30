/// Địa chỉ máy chủ mặc định, cài lúc build bằng `--dart-define=ARILY_API_BASE_URL=...`.
///
/// Thứ tự ưu tiên khi dùng: URL người dùng đã lưu (Nâng cao) > dart-define > [devDefault].
class ServerConfig {
  const ServerConfig._();

  /// Mặc định khi build không truyền dart-define (chạy dev, máy local).
  static const devDefault = 'http://localhost/';

  /// Giá trị build prod. TODO: thay bằng domain thật khi có; hiện chỉ là placeholder.
  static const prodPlaceholder = 'https://api.arily.vn/';

  static const _fromDefine = String.fromEnvironment('ARILY_API_BASE_URL');

  /// URL mặc định của bản build này: dart-define nếu có, không thì [devDefault].
  static String get defaultBaseUrl => resolveDefault(_fromDefine);

  /// Tách riêng để test (String.fromEnvironment là hằng lúc biên dịch).
  static String resolveDefault(String defineValue) {
    final v = defineValue.trim();
    return v.isEmpty ? devDefault : v;
  }
}
