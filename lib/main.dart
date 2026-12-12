import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as tzdata;

import 'daily.dart';
import 'services.dart';
import 'ui.dart';

Future<void> main(List<String> args) async {
  WidgetsFlutterBinding.ensureInitialized();
  tzdata.initializeTimeZones();
  await Prefs.init();
  for (final a in args) {
    if (a.startsWith('--lang=')) await Prefs.setLangSilent(a.substring(7));
  }
  await Daily.load();
  await Autostart.init();
  await Win.init();
  runApp(const VakitApp());
  await Tray.init();
  Win.goFullAfterStart();
  Updater.start();
}
