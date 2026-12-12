import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;
import 'package:launch_at_startup/launch_at_startup.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tray_manager/tray_manager.dart';
import 'package:window_manager/window_manager.dart';

import 'i18n.dart';
import 'prayer.dart';
import 'version.dart';

const compactSize = Size(380, 178);
const bigSize = Size(440, 700);
const appName = 'NamazVakitleri';
const repo = 'kerimbaran91/Vakitler';

/// Gespeicherte Einstellungen
class Prefs {
  static late SharedPreferences p;
  static Future<void> init() async {
    p = await SharedPreferences.getInstance();
    L.lang.value = p.getString('lang') ?? 'tr';
  }

  static bool get autoUpdate => p.getBool('autoUpdate') ?? true;
  static set autoUpdate(bool v) => p.setBool('autoUpdate', v);
  static bool get onTop => p.getBool('onTop') ?? false;
  static set onTop(bool v) => p.setBool('onTop', v);
  static bool get compact => p.getBool('compact') ?? true;
  static set compact(bool v) => p.setBool('compact', v);
  static Offset? pos(String mode) {
    final x = p.getDouble('${mode}X'), y = p.getDouble('${mode}Y');
    return x == null || y == null ? null : Offset(x, y);
  }

  static void setPos(String mode, Offset o) {
    p.setDouble('${mode}X', o.dx);
    p.setDouble('${mode}Y', o.dy);
  }

  static Future<void> setLangSilent(String c) async {
    L.lang.value = c;
    await p.setString('lang', c);
  }

  static Future<void> setLang(String c) async {
    L.lang.value = c;
    await p.setString('lang', c);
    await Tray.refresh();
  }
}

/// Fenster: kleine Box oder großes Fenster. Schließen = verstecken.
class Win with WindowListener {
  static final i = Win();
  static final compact = ValueNotifier<bool>(true);
  bool _moving = false;

  static Future<void> init({required bool autostart}) async {
    await windowManager.ensureInitialized();
    compact.value = autostart ? true : Prefs.compact;
    final opts = WindowOptions(
      size: compact.value ? compactSize : bigSize,
      backgroundColor: const Color(0xFF06140F),
      skipTaskbar: compact.value,
      titleBarStyle: TitleBarStyle.hidden,
      windowButtonVisibility: false,
      title: 'Namaz Vakitleri',
    );
    windowManager.addListener(i);
    await windowManager.waitUntilReadyToShow(opts, () async {
      await windowManager.setPreventClose(true);
      await windowManager.setResizable(false);
      await windowManager.setMaximizable(false);
      await windowManager.setAlwaysOnTop(Prefs.onTop);
      await i._place();
      await windowManager.show();
      if (!autostart) await windowManager.focus();
    });
  }

  String get _mode => compact.value ? 'compact' : 'big';

  Future<void> _place() async {
    _moving = true;
    final saved = Prefs.pos(_mode);
    if (saved != null && await _onScreen(saved)) {
      await windowManager.setPosition(saved);
    } else {
      await windowManager.setAlignment(compact.value ? Alignment.bottomRight : Alignment.center);
    }
    _moving = false;
  }

  /// Gespeicherte Position nur benutzen, wenn sie auf einem Bildschirm liegt.
  Future<bool> _onScreen(Offset o) async {
    // Grober Schutz gegen Positionen weit außerhalb (z. B. nach Monitorwechsel)
    return o.dx > -200 && o.dy > -50 && o.dx < 7000 && o.dy < 4000;
  }

  static Future<void> setCompact(bool v) async {
    compact.value = v;
    Prefs.compact = v;
    i._moving = true;
    await windowManager.setSkipTaskbar(v);
    await windowManager.setSize(v ? compactSize : bigSize);
    await i._place();
    await windowManager.show();
    await windowManager.focus();
    await Tray.refresh();
  }

  static Future<void> toggleVisible() async {
    if (await windowManager.isVisible() && !await windowManager.isMinimized()) {
      await windowManager.hide();
    } else {
      await windowManager.show();
      await windowManager.focus();
    }
  }

  static Future<void> setOnTop(bool v) async {
    Prefs.onTop = v;
    await windowManager.setAlwaysOnTop(v);
    await Tray.refresh();
  }

  @override
  void onWindowClose() => windowManager.hide();

  @override
  void onWindowMoved() async {
    if (_moving) return;
    Prefs.setPos(_mode, await windowManager.getPosition());
  }
}

/// Windows-Autostart
class Autostart {
  static Future<void> init() async {
    launchAtStartup.setup(appName: appName, appPath: Platform.resolvedExecutable, args: ['--autostart']);
    // Beim ersten Start automatisch einschalten
    if (Prefs.p.getBool('autostartInit') != true) {
      await Prefs.p.setBool('autostartInit', true);
      try {
        await launchAtStartup.enable();
      } catch (_) {}
    }
  }

  static Future<bool> enabled() async {
    try {
      return await launchAtStartup.isEnabled();
    } catch (_) {
      return false;
    }
  }

  static Future<void> set(bool v) async {
    try {
      v ? await launchAtStartup.enable() : await launchAtStartup.disable();
    } catch (_) {}
    await Tray.refresh();
  }
}

/// Symbol neben der Uhr
class Tray with TrayListener {
  static final i = Tray();
  static Timer? _t;

  static Future<void> init() async {
    await trayManager.setIcon('assets/img/tray.ico');
    trayManager.addListener(i);
    await refresh();
    _t = Timer.periodic(const Duration(seconds: 20), (_) => _tooltip());
  }

  static Future<void> _tooltip() async {
    final s = Prayer.status();
    final when = s.tomorrow ? ' (${L.t('tomorrow')})' : '';
    try {
      await trayManager.setToolTip(
          '${L.t('title')} · ${L.t(s.nextKey)} ${Prayer.hm(s.nextT)}$when\n${L.remain(s.secsLeft)} ${L.t('left')}');
    } catch (_) {}
  }

  static Future<void> refresh() async {
    final auto = await Autostart.enabled();
    final menu = Menu(items: [
      MenuItem(key: 'show', label: L.t('show')),
      MenuItem(key: 'mode', label: Win.compact.value ? L.t('big') : L.t('compact')),
      MenuItem.separator(),
      MenuItem(key: 'lang_tr', label: 'Türkçe${L.code == 'tr' ? '  ✓' : ''}'),
      MenuItem(key: 'lang_de', label: 'Deutsch${L.code == 'de' ? '  ✓' : ''}'),
      MenuItem(key: 'lang_ar', label: 'العربية${L.code == 'ar' ? '  ✓' : ''}'),
      MenuItem.separator(),
      MenuItem(key: 'auto', label: '${L.t('autostart')}${auto ? '  ✓' : ''}'),
      MenuItem(key: 'top', label: '${L.t('ontop')}${Prefs.onTop ? '  ✓' : ''}'),
      MenuItem(key: 'upd', label: '${L.t('autoupdate')}${Prefs.autoUpdate ? '  ✓' : ''}'),
      MenuItem(key: 'ver', label: '${L.t('version')} $appVersion', disabled: true),
      MenuItem.separator(),
      MenuItem(key: 'quit', label: L.t('quit')),
    ]);
    try {
      await trayManager.setContextMenu(menu);
    } catch (_) {}
    await _tooltip();
  }

  @override
  void onTrayIconMouseDown() => Win.toggleVisible();

  @override
  void onTrayIconRightMouseDown() => trayManager.popUpContextMenu();

  @override
  void onTrayMenuItemClick(MenuItem item) async {
    switch (item.key) {
      case 'show':
        await windowManager.show();
        await windowManager.focus();
      case 'mode':
        await Win.setCompact(!Win.compact.value);
      case 'lang_tr':
      case 'lang_de':
      case 'lang_ar':
        await Prefs.setLang(item.key!.substring(5));
      case 'auto':
        await Autostart.set(!await Autostart.enabled());
      case 'top':
        await Win.setOnTop(!Prefs.onTop);
      case 'upd':
        Prefs.autoUpdate = !Prefs.autoUpdate;
        await refresh();
        if (Prefs.autoUpdate) Updater.check();
      case 'quit':
        await quitApp();
    }
  }
}

Future<void> quitApp() async {
  Tray._t?.cancel();
  try {
    await trayManager.destroy();
  } catch (_) {}
  await windowManager.setPreventClose(false);
  await windowManager.destroy();
  exit(0);
}

/// Automatische Updates über GitHub Releases
class Updater {
  static final status = ValueNotifier<String?>(null);
  static bool _busy = false;

  static void start() {
    Future.delayed(const Duration(seconds: 20), check);
    Timer.periodic(const Duration(hours: 4), (_) => check());
  }

  static bool newer(String a, String b) {
    List<int> n(String s) => s.replaceAll(RegExp(r'[^0-9.]'), '').split('.').map((x) => int.tryParse(x) ?? 0).toList();
    final x = n(a), y = n(b);
    for (var k = 0; k < 4; k++) {
      final p = k < x.length ? x[k] : 0, q = k < y.length ? y[k] : 0;
      if (p != q) return p > q;
    }
    return false;
  }

  /// Gibt true zurück, wenn ein Update installiert wird.
  static Future<bool> check({bool force = false}) async {
    if (_busy || (!Prefs.autoUpdate && !force)) return false;
    _busy = true;
    try {
      final r = await http.get(Uri.parse('https://api.github.com/repos/$repo/releases/latest'),
          headers: {'User-Agent': 'NamazVakitleri', 'Accept': 'application/vnd.github+json'}).timeout(const Duration(seconds: 20));
      if (r.statusCode != 200) return false;
      final j = jsonDecode(r.body);
      final tag = (j['tag_name'] ?? '').toString();
      if (!newer(tag, appVersion)) return false;
      final asset = (j['assets'] as List).cast<Map>().firstWhere(
          (a) => a['name'].toString().toLowerCase().endsWith('.exe'),
          orElse: () => {});
      final url = asset['browser_download_url'];
      if (url == null) return false;
      status.value = L.t('updating');
      final file = File('${Directory.systemTemp.path}\\NamazVakitleri_update_$tag.exe');
      final req = await http.Client().send(http.Request('GET', Uri.parse(url)));
      if (req.statusCode != 200) throw 'download';
      final sink = file.openWrite();
      await req.stream.pipe(sink);
      if (await file.length() < 1000000) throw 'size';
      await Process.start(file.path, ['/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'],
          mode: ProcessStartMode.detached);
      await Future.delayed(const Duration(milliseconds: 400));
      await quitApp();
      return true;
    } catch (_) {
      status.value = null;
      return false;
    } finally {
      _busy = false;
    }
  }
}
