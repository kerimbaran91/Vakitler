import 'dart:async';
import 'dart:convert';
import 'dart:ffi' as ffi;
import 'dart:io';

import 'package:ffi/ffi.dart' show calloc;
import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;
import 'package:launch_at_startup/launch_at_startup.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tray_manager/tray_manager.dart';
import 'package:window_manager/window_manager.dart';

import 'i18n.dart';
import 'kayit.dart';
import 'olaylar.dart';
import 'prayer.dart';
import 'ramazan.dart';
import 'reporter.dart';
import 'version.dart';

const appName = 'NamazVakitleri';
const repo = 'kerimbaran91/Vakitler';

/// Gespeicherte Einstellungen
class Prefs {
  static late SharedPreferences p;
  static Future<void> init() async {
    p = await SharedPreferences.getInstance();
    L.lang.value = 'tr'; // Program dili sadece Türkçe
  }

  static bool get autoUpdate => p.getBool('autoUpdate') ?? true;
  static bool get front => p.getBool('hepOnde') ?? true;
  static set front(bool v) => p.setBool('hepOnde', v);
  static set autoUpdate(bool v) => p.setBool('autoUpdate', v);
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

/// Fenster: immer Vollbild (Moschee-Bildschirm). Esc = Vollbild verlassen.
class Win with WindowListener {
  static final i = Win();
  static final full = ValueNotifier<bool>(true);

  static Future<void> init() async {
    await windowManager.ensureInitialized();
    const opts = WindowOptions(
      size: Size(1280, 720),
      center: true,
      backgroundColor: Color(0xFF06140F),
      titleBarStyle: TitleBarStyle.hidden,
      windowButtonVisibility: false,
      title: 'Namaz Vakitleri',
    );
    windowManager.addListener(i);
    await windowManager.waitUntilReadyToShow(opts, () async {
      await windowManager.setPreventClose(true);
      await windowManager.show();
      await windowManager.focus();
    });
  }

  /// Nach dem ersten Bild in den Vollbildmodus wechseln.
  static Future<void> goFullAfterStart() async {
    await Future.delayed(const Duration(milliseconds: 800));
    try {
      await windowManager.setFullScreen(true).timeout(const Duration(seconds: 5));
      full.value = true;
      await _applyFront();
    } catch (_) {}
    await Tray.refresh();
    _guard ??= Timer.periodic(const Duration(seconds: 5), (_) => _check());
  }

  static Timer? _guard;

  /// Im Vollbild immer ganz vorne (falls eingeschaltet), als Fenster nicht.
  static Future<void> _applyFront() async {
    try {
      await windowManager.setAlwaysOnTop(full.value && Prefs.front);
    } catch (_) {}
  }

  static int _seen = 0, _hwndSeen = 0, _tries = 0;
  static DateTime _pause = DateTime(2000);

  /// Alle 5 s nachsehen (nur lesen). Eingegriffen wird nur, wenn wirklich etwas davor liegt –
  /// „vorne“ wird nie aus- und wieder eingeschaltet, das ließ den Bildschirm flackern.
  static Future<void> _check() async {
    try {
      if (!full.value) {
        if (Idle.seconds() >= 600) await setFull(true);
        return;
      }
      if (!Prefs.front) return;
      if (await windowManager.isMinimized()) {
        Rep.event('Pencere küçültülmüştü, geri açıldı');
        await windowManager.restore();
      }
      if (!await windowManager.isVisible()) {
        Rep.event('Pencere gizliydi, geri açıldı');
        await windowManager.show();
      }
      if (!Native.isTopmost()) {
        Rep.event('„Hep önde“ kapanmıştı, tekrar açıldı');
        await windowManager.setAlwaysOnTop(true);
      }
      final c = Native.cover();
      if (c == null) {
        _seen = 0;
        return;
      }
      if (c.hwnd != _hwndSeen) {
        _hwndSeen = c.hwnd;
        _seen = _tries = 0;
        Rep.event('Öne pencere geçti: $c');
      }
      // Zwei Mal hintereinander gesehen und niemand arbeitet gerade am PC
      if (++_seen < 2 || Idle.seconds() < 15 || DateTime.now().isBefore(_pause)) return;
      // Drängt sich dasselbe Fenster immer wieder vor, nicht dagegen anflackern
      if (++_tries > 3) {
        _tries = 0;
        _pause = DateTime.now().add(const Duration(minutes: 10));
        Rep.event('$c sürekli öne geçiyor, 10 dakika beklenecek');
        return;
      }
      Native.raise();
      _seen = 0;
      Rep.log('Vakitler tekrar öne alındı');
    } catch (e) {
      if (!_failed) Rep.log('Ön plan kontrolü hatası: $e');
      _failed = true;
    }
  }

  static bool _failed = false;

  static Future<void> setFull(bool v) async {
    full.value = v;
    if (!await windowManager.isVisible()) await windowManager.show();
    await windowManager.setFullScreen(v);
    await _applyFront();
    if (!v) {
      await windowManager.setSize(const Size(1280, 720));
      await windowManager.center();
    }
    await windowManager.focus();
    await Tray.refresh();
  }

  static Future<void> showFull() => setFull(true);

  @override
  void onWindowClose() async {
    // Nicht beenden – der Bildschirm in der Moschee soll weiterlaufen.
    await setFull(true);
  }

  @override
  void onWindowLeaveFullScreen() {
    full.value = false;
    _applyFront();
    Tray.refresh();
  }

  @override
  void onWindowEnterFullScreen() {
    full.value = true;
    Tray.refresh();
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
      MenuItem(key: 'full', label: L.t('fullscreen')),
      MenuItem.separator(),
      MenuItem(key: 'protokol', label: 'Protokol gönder'),
      MenuItem.separator(),
      MenuItem(key: 'test_ram', label: 'Ramazan modunu dene${Ramazan.testRamazan ? '  ✓' : ''}'),
      MenuItem(key: 'test_bay', label: 'Bayram ekranını dene${Ramazan.testBayram ? '  ✓' : ''}'),
      MenuItem.separator(),
      MenuItem(key: 'auto', label: '${L.t('autostart')}${auto ? '  ✓' : ''}'),
      MenuItem(key: 'front', label: 'Hep önde${Prefs.front ? '  ✓' : ''}'),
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
  void onTrayIconMouseDown() => Win.showFull();

  @override
  void onTrayIconRightMouseDown() => trayManager.popUpContextMenu();

  @override
  void onTrayMenuItemClick(MenuItem item) async {
    switch (item.key) {
      case 'full':
        await Win.showFull();
      case 'protokol':
        await Rep.manual();
      case 'test_ram':
        Ramazan.setTest(ramazan: !Ramazan.testRamazan, bayram: false);
        await refresh();
      case 'test_bay':
        Ramazan.setTest(bayram: !Ramazan.testBayram, ramazan: false);
        await refresh();
      case 'auto':
        await Autostart.set(!await Autostart.enabled());
      case 'front':
        Prefs.front = !Prefs.front;
        await Win._applyFront();
        await refresh();
      case 'upd':
        Prefs.autoUpdate = !Prefs.autoUpdate;
        await refresh();
        if (Prefs.autoUpdate) Updater.check();
      case 'quit':
        await quitApp();
    }
  }
}

Future<void> quitApp({String why = 'Çıkış'}) async {
  Rep.cleanExit(why);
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
  static String? _target;

  static void start() {
    Future.delayed(const Duration(seconds: 20), check);
    Timer.periodic(const Duration(minutes: 10), (_) => check());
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
    // Kurz vor einem Gebet nicht aktualisieren (Bildschirm wäre kurz schwarz)
    if (Kayit.active || (!force && Prayer.status().secsLeft < 120)) return false;
    _busy = true;
    try {
      final r = await http.get(Uri.parse('https://api.github.com/repos/$repo/releases/latest'),
          headers: {'User-Agent': 'NamazVakitleri', 'Accept': 'application/vnd.github+json'}).timeout(const Duration(seconds: 20));
      if (r.statusCode != 200) return false;
      final j = jsonDecode(r.body);
      final tag = (j['tag_name'] ?? '').toString();
      if (!newer(tag, appVersion)) return false;
      _target = tag;
      final asset = (j['assets'] as List).cast<Map>().firstWhere(
          (a) => a['name'].toString().toLowerCase().endsWith('.exe'),
          orElse: () => {});
      final url = asset['browser_download_url'];
      if (url == null) return false;
      final file = File('${Directory.systemTemp.path}\\NamazVakitleri_update_$tag.exe');
      final req = await http.Client().send(http.Request('GET', Uri.parse(url)));
      if (req.statusCode != 200) throw _UpdErr('İndirme hatası: HTTP ${req.statusCode}');
      final sink = file.openWrite();
      await req.stream.pipe(sink);
      final want = asset['size'];
      final got = await file.length();
      if (got < 1000000 || (want is int && got != want)) throw _UpdErr('Dosya eksik indi: $got / $want bayt');
      // Kurz vor einem Gebet nicht installieren (Download kann gedauert haben)
      if (Kayit.active || Prayer.status().secsLeft < 120) return false;
      Rep.updateStarted(appVersion, tag);
      status.value = 'Güncelleniyor, birkaç saniye…';
      try {
        await Process.start(file.path, ['/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SPLASH=1'],
            mode: ProcessStartMode.detached);
      } catch (e) {
        Prefs.p.remove('upd_pending');
        throw _UpdErr('Kurulum başlatılamadı: $e');
      }
      await Future.delayed(const Duration(milliseconds: 400));
      await quitApp(why: 'Güncelleme $tag');
      return true;
    } on SocketException catch (_) {
      Rep.offline();
      status.value = null;
      return false;
    } on TimeoutException catch (_) {
      Rep.offline();
      status.value = null;
      return false;
    } on _UpdErr catch (e) {
      Rep.updateFailed(_target ?? '?', e.msg);
      status.value = null;
      return false;
    } catch (e) {
      Rep.log('Güncelleme hatası: $e');
      status.value = null;
      return false;
    } finally {
      _busy = false;
    }
  }
}

class _UpdErr {
  final String msg;
  _UpdErr(this.msg);
}

/// Zeit seit der letzten Maus-/Tastatureingabe am ganzen PC (Windows).
class Idle {
  static int Function(ffi.Pointer<ffi.Uint32>)? _gli;
  static int Function()? _tick;

  static int seconds() {
    try {
      _gli ??= ffi.DynamicLibrary.open('user32.dll')
          .lookupFunction<ffi.Int32 Function(ffi.Pointer<ffi.Uint32>), int Function(ffi.Pointer<ffi.Uint32>)>('GetLastInputInfo');
      _tick ??= ffi.DynamicLibrary.open('kernel32.dll').lookupFunction<ffi.Uint32 Function(), int Function()>('GetTickCount');
      final p = calloc<ffi.Uint32>(2);
      try {
        p[0] = 8; // cbSize
        if (_gli!(p) == 0) return 0;
        final diff = (_tick!() - p[1]) & 0xFFFFFFFF;
        return diff ~/ 1000;
      } finally {
        calloc.free(p);
      }
    } catch (_) {
      return 0;
    }
  }
}
