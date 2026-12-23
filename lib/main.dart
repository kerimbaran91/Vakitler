import 'dart:async';

import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;

import 'clock.dart';
import 'daily.dart';
import 'diyanet.dart';
import 'kayit.dart';
import 'olaylar.dart';
import 'prayer.dart';
import 'ramazan.dart';
import 'reporter.dart';
import 'services.dart';
import 'ui.dart';

Future<void> main(List<String> args) async {
  FlutterError.onError = (d) => Rep.error(d.exception, d.stack);
  runZonedGuarded(() => _main(args), (e, st) => Rep.error(e, st));
}

Future<void> _main(List<String> args) async {
  WidgetsFlutterBinding.ensureInitialized();
  tzdata.initializeTimeZones();
  await Prefs.init();
  await Rep.init(Prefs.p, args);
  // Nur für den automatischen Bildschirmtest beim Bauen
  if (args.contains('--test-ramazan')) Ramazan.setTest(ramazan: true);
  if (args.contains('--test-bayram')) Ramazan.setTest(bayram: true);
  // Test: --test-tarih=2027-02-08 und/oder --test-saat=13:00
  String? td, ts;
  for (final a in args) {
    if (a.startsWith('--test-tarih=')) td = a.substring(13);
    if (a.startsWith('--test-saat=')) ts = a.substring(12);
  }
  if (td != null || ts != null) {
    final b = Prayer.nowBerlin();
    final dp = td?.split('-').map(int.parse).toList() ?? [b.year, b.month, b.day];
    final hp = ts?.split(':').map(int.parse).toList() ?? [b.hour, b.minute];
    final target = tz.TZDateTime(Prayer.berlin, dp[0], dp[1], dp[2], hp[0], hp[1]);
    Prayer.offset = target.difference(b);
  }
  await Daily.load();
  await Diyanet.load();
  await Autostart.init();
  await Win.init();
  runApp(const VakitApp());
  await Tray.init();
  if (!args.contains('--nofull')) Win.goFullAfterStart();
  Olay.start();
  Kayit.start(forceSend: args.contains('--kayit-gonder'), istekTest: args.contains('--istek-test'));
  Clock.start();
  Updater.start();
  Future.delayed(const Duration(seconds: 45), Rep.ensureWatchdog);
}
