import 'dart:async';
import 'dart:ffi';
import 'dart:io';

import 'package:ffi/ffi.dart';
import 'package:flutter/scheduler.dart';

import 'prayer.dart';
import 'reporter.dart';

/// Ein fremdes Fenster, das vor den Gebetszeiten liegt.
class Cover {
  final int hwnd;
  final String exe, cls, rect;
  Cover(this.hwnd, this.exe, this.cls, this.rect);
  @override
  String toString() => '$exe [$cls] $rect';
}

/// Lesende Windows-Abfragen (ohne sichtbare Wirkung) und das Nach-vorne-Holen.
class Native {
  static final _u = DynamicLibrary.open('user32.dll');
  static final _k = DynamicLibrary.open('kernel32.dll');
  static final _d = DynamicLibrary.open('dwmapi.dll');

  static final _find = _u.lookupFunction<IntPtr Function(Pointer<Utf16>, Pointer<Utf16>),
      int Function(Pointer<Utf16>, Pointer<Utf16>)>('FindWindowW');
  static final _getLong =
      _u.lookupFunction<IntPtr Function(IntPtr, Int32), int Function(int, int)>('GetWindowLongPtrW');
  static final _getWindow = _u.lookupFunction<IntPtr Function(IntPtr, Uint32), int Function(int, int)>('GetWindow');
  static final _visible = _u.lookupFunction<Int32 Function(IntPtr), int Function(int)>('IsWindowVisible');
  static final _iconic = _u.lookupFunction<Int32 Function(IntPtr), int Function(int)>('IsIconic');
  static final _rect = _u.lookupFunction<Int32 Function(IntPtr, Pointer<Int32>), int Function(int, Pointer<Int32>)>(
      'GetWindowRect');
  static final _cls = _u.lookupFunction<Int32 Function(IntPtr, Pointer<Utf16>, Int32),
      int Function(int, Pointer<Utf16>, int)>('GetClassNameW');
  static final _pid = _u.lookupFunction<Uint32 Function(IntPtr, Pointer<Uint32>), int Function(int, Pointer<Uint32>)>(
      'GetWindowThreadProcessId');
  static final _fg = _u.lookupFunction<IntPtr Function(), int Function()>('GetForegroundWindow');
  static final _metric = _u.lookupFunction<Int32 Function(Int32), int Function(int)>('GetSystemMetrics');
  static final _setPos = _u.lookupFunction<Int32 Function(IntPtr, IntPtr, Int32, Int32, Int32, Int32, Uint32),
      int Function(int, int, int, int, int, int, int)>('SetWindowPos');
  static final _cloaked = _d.lookupFunction<Int32 Function(IntPtr, Uint32, Pointer<Uint32>, Uint32),
      int Function(int, int, Pointer<Uint32>, int)>('DwmGetWindowAttribute');
  static final _open =
      _k.lookupFunction<IntPtr Function(Uint32, Int32, Uint32), int Function(int, int, int)>('OpenProcess');
  static final _close = _k.lookupFunction<Int32 Function(IntPtr), int Function(int)>('CloseHandle');
  static final _image = _k.lookupFunction<Int32 Function(IntPtr, Uint32, Pointer<Utf16>, Pointer<Uint32>),
      int Function(int, int, Pointer<Utf16>, Pointer<Uint32>)>('QueryFullProcessImageNameW');

  static int _hwnd = 0;
  static int get hwnd {
    if (_hwnd != 0) return _hwnd;
    final c = 'FLUTTER_RUNNER_WIN32_WINDOW'.toNativeUtf16();
    final t = 'Namaz Vakitleri'.toNativeUtf16();
    try {
      return _hwnd = _find(c, t);
    } finally {
      calloc.free(c);
      calloc.free(t);
    }
  }

  static bool isTopmost() => hwnd == 0 || _getLong(hwnd, -20) & 0x8 != 0;

  /// In einem Schritt ganz nach vorne – ohne „vorne“ vorher auszuschalten, ohne Fokus, Größe oder Position zu ändern.
  static bool raise() => hwnd != 0 && _setPos(hwnd, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010) != 0;

  static int pidOf(int w) {
    final p = calloc<Uint32>();
    try {
      _pid(w, p);
      return p.value;
    } finally {
      calloc.free(p);
    }
  }

  /// Nur der Programmname (z. B. chrome.exe), nie der Fenstertitel.
  static String exeOf(int w) {
    final h = _open(0x1000, 0, pidOf(w));
    if (h == 0) return '?';
    final buf = calloc<Uint16>(1024);
    final n = calloc<Uint32>()..value = 1024;
    try {
      if (_image(h, 0, buf.cast(), n) == 0) return '?';
      return buf.cast<Utf16>().toDartString().split('\\').last;
    } finally {
      calloc.free(buf);
      calloc.free(n);
      _close(h);
    }
  }

  static String classOf(int w) {
    final buf = calloc<Uint16>(256);
    try {
      _cls(w, buf.cast(), 256);
      return buf.cast<Utf16>().toDartString();
    } finally {
      calloc.free(buf);
    }
  }

  static List<int>? rectOf(int w) {
    final r = calloc<Int32>(4);
    try {
      return _rect(w, r) == 0 ? null : [r[0], r[1], r[2], r[3]];
    } finally {
      calloc.free(r);
    }
  }

  static bool _isCloaked(int w) {
    final v = calloc<Uint32>();
    try {
      return _cloaked(w, 14, v, 4) == 0 && v.value != 0;
    } finally {
      calloc.free(v);
    }
  }

  /// Erstes sichtbares fremdes Fenster, das vor unserem liegt und es überdeckt.
  static Cover? cover() {
    final me = hwnd;
    if (me == 0) return null;
    final m = rectOf(me);
    if (m == null) return null;
    var w = me;
    for (var i = 0; i < 300; i++) {
      w = _getWindow(w, 3); // GW_HWNDPREV: eins weiter vorne
      if (w == 0) return null;
      if (_visible(w) == 0 || _iconic(w) != 0) continue;
      if (_getLong(w, -20) & 0x20 != 0) continue; // durchklickbare Overlays
      final r = rectOf(w);
      if (r == null) continue;
      final ow = (r[2] < m[2] ? r[2] : m[2]) - (r[0] > m[0] ? r[0] : m[0]);
      final oh = (r[3] < m[3] ? r[3] : m[3]) - (r[1] > m[1] ? r[1] : m[1]);
      if (ow < 40 || oh < 30) continue;
      if (_isCloaked(w) || pidOf(w) == pid) continue;
      return Cover(w, exeOf(w), classOf(w), '${r[2] - r[0]}x${r[3] - r[1]}');
    }
    return null;
  }

  static String screen() => '${_metric(0)}x${_metric(1)}, ${_metric(80)} ekran';

  static String foreground() {
    final w = _fg();
    if (w == 0) return 'yok';
    return pidOf(w) == pid ? 'NamazVakitleri' : '${exeOf(w)} [${classOf(w)}]';
  }
}

/// Ekran-Olayları: schreibt mit Uhrzeit auf, was ein Flackern verursachen kann.
class Olay {
  static String? _screen, _fg;
  static int slow = 0, frames = 0, worst = 0;
  static int peak = 0; // längste Zeichenzeit seit Aufnahmebeginn
  static DateTime _lastSlowLog = DateTime(2000);
  static int _nativeRead = 0;
  static File? _native;

  static void start() {
    final base = Platform.environment['LOCALAPPDATA'] ?? Directory.systemTemp.path;
    _native = File('$base\\NamazVakitleri\\olaylar.txt');
    try {
      if (_native!.existsSync()) _native!.deleteSync();
    } catch (_) {}
    SchedulerBinding.instance.addTimingsCallback(_timings);
    Timer.periodic(const Duration(seconds: 5), (_) => _poll());
    Timer(const Duration(seconds: 4), _poll);
    String? key;
    Timer.periodic(const Duration(seconds: 1), (_) {
      final k = Prayer.status().nextKey;
      if (key != null && key != k) Rep.log('Vakit değişti, sıradaki: $k');
      key = k;
    });
  }

  static void _timings(List<FrameTiming> ts) {
    for (final t in ts) {
      frames++;
      final ms = t.totalSpan.inMilliseconds;
      if (ms > worst) worst = ms;
      if (ms > peak) peak = ms;
      if (ms < 300) continue;
      slow++;
      final now = DateTime.now();
      if (now.difference(_lastSlowLog).inSeconds >= 60) {
        _lastSlowLog = now;
        Rep.log('Çizim takıldı: $ms ms');
      }
    }
  }

  static void _poll() {
    try {
      final s = Native.screen();
      if (_screen == null) Rep.log('Ekran: $s');
      if (_screen != null && _screen != s) Rep.event('Ekran değişti: $_screen → $s');
      _screen = s;
      final f = Native.foreground();
      if (_fg != f) Rep.log('Etkin pencere: $f');
      _fg = f;
    } catch (e) {
      if (_screen == null) Rep.log('Ekran bilgisi okunamadı: $e');
      _screen ??= '?';
    }
    _readNative();
  }

  /// Vom Windows-Teil (flutter_window.cpp) sofort notierte Ereignisse übernehmen.
  static void _readNative() {
    try {
      final f = _native;
      if (f == null || !f.existsSync()) return;
      final lines = f.readAsLinesSync();
      for (final l in lines.skip(_nativeRead)) {
        l.contains('Ekran') || l.contains('DWM') ? Rep.event('Windows $l') : Rep.log('Windows $l');
      }
      _nativeRead = lines.length;
    } catch (_) {}
  }

  static String report() => '$frames kare, $slow takılma, en uzun $worst ms';

  static void reset() => slow = frames = worst = 0;

  /// Grafikkarte und Treiberfehler der letzten 24 h aus dem Windows-Ereignisprotokoll.
  static Future<String> gpu() async {
    final out = StringBuffer();
    try {
      final r = await Process.run('powershell', [
        '-NoProfile', '-NonInteractive', '-WindowStyle', 'Hidden', '-Command',
        r'Get-CimInstance Win32_VideoController | ForEach-Object { "$($_.Name) | sürücü $($_.DriverVersion) | $($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution) $($_.CurrentRefreshRate) Hz" }; '
            r'$e = Get-WinEvent -FilterHashtable @{LogName="System"; StartTime=(Get-Date).AddDays(-1)} -ErrorAction SilentlyContinue | Where-Object { $_.ProviderName -match "^(Display|nvlddmkm|amdkmdag|amdwddmg|igfx.*)$" -or ($_.Id -eq 41 -and $_.ProviderName -match "Kernel-Power") }; '
            r'"Ekran kartı hatası (24 saat): $(@($e).Count)"; $e | Select-Object -First 10 | ForEach-Object { "$($_.TimeCreated.ToString("s")) $($_.ProviderName) $($_.Id)" }',
      ]).timeout(const Duration(seconds: 60));
      out.write(r.stdout.toString().trim());
      if (r.exitCode != 0) out.write(' (kod ${r.exitCode})');
    } catch (e) {
      out.write('okunamadı: $e');
    }
    return out.toString();
  }
}
