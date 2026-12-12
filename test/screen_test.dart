import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:timezone/data/latest.dart' as tzdata;
import 'package:vakitler/daily.dart';
import 'package:vakitler/ui.dart';

void main() {
  testWidgets('Bildschirm', (t) async {
    tzdata.initializeTimeZones();
    await t.runAsync(() => Daily.load());
    t.view.physicalSize = const Size(1920, 1080);
    t.view.devicePixelRatio = 1;
    await t.pumpWidget(const VakitApp());
    await t.pump(const Duration(seconds: 2));
    await expectLater(find.byType(VakitApp), matchesGoldenFile('ekran_test.png'));
  });
}
