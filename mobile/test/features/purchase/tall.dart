import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

/// Màn hình test cao để ListView dựng hết các nút ở cuối form / chi tiết.
void tall(WidgetTester t) {
  t.view.physicalSize = const Size(800, 3000);
  t.view.devicePixelRatio = 1;
  addTearDown(t.view.reset);
}
