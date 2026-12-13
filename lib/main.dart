import 'dart:async';

import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as tzdata;

import 'daily.dart';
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
  for (final a in args) {
    if (a.startsWith('--test-saat=')) {
      final hm = a.substring(12).split(':');
      final b = Prayer.nowBerlin();
      final target = DateTime(b.year, b.month, b.day, int.parse(hm[0]), int.parse(hm[1]));
      Prayer.offset = target.difference(DateTime(b.year, b.month, b.day, b.hour, b.minute, b.second));
    }
  }
  await Daily.load();
  await Autostart.init();
  await Win.init();
  runApp(const VakitApp());
  await Tray.init();
  if (!args.contains('--nofull')) Win.goFullAfterStart();
  Updater.start();
  Future.delayed(const Duration(seconds: 45), Rep.ensureWatchdog);
}
