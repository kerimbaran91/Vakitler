import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as tzdata;

import 'daily.dart';
import 'services.dart';
import 'ui.dart';

/// Fehlerprotokoll in %TEMP%\NamazVakitleri_log.txt
void log(Object msg) {
  try {
    File('${Directory.systemTemp.path}\\NamazVakitleri_log.txt')
        .writeAsStringSync('${DateTime.now().toIso8601String()} $msg\n', mode: FileMode.append);
  } catch (_) {}
}

Future<void> main(List<String> args) async {
  FlutterError.onError = (d) {
    log('FlutterError: ${d.exceptionAsString()}\n${d.stack}');
  };
  runZonedGuarded(() => _main(args), (e, st) => log('Zone: $e\n$st'));
}

Future<void> _main(List<String> args) async {
  WidgetsFlutterBinding.ensureInitialized();
  log('start $args');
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
  if (!args.contains('--nofull')) Win.goFullAfterStart();
  log('init done');
  Updater.start();
}
