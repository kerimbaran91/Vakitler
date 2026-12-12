import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as tzdata;

import 'daily.dart';
import 'services.dart';
import 'ui.dart';

Future<void> main(List<String> args) async {
  WidgetsFlutterBinding.ensureInitialized();
  tzdata.initializeTimeZones();
  final autostart = args.contains('--autostart');
  await Prefs.init();
  // Nur für den automatischen Bildschirmtest beim Bauen
  for (final a in args) {
    if (a.startsWith('--lang=')) await Prefs.setLangSilent(a.substring(7));
  }
  if (args.contains('--big')) Prefs.compact = false;
  if (args.contains('--small')) Prefs.compact = true;
  await Daily.load();
  await Autostart.init();
  await Win.init(autostart: autostart);
  runApp(const VakitApp());
  await Tray.init();
  Updater.start();
}
