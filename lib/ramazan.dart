import 'package:flutter/foundation.dart';
import 'package:hijri/hijri_calendar.dart';

import 'diyanet.dart';
import 'prayer.dart';

/// Ramazan / Bayram – wird jedes Jahr automatisch über den Hicri-Kalender erkannt.
class Ramazan {
  static bool testRamazan = false, testBayram = false;
  static DateTime? _testUntil;
  static final changed = ValueNotifier<int>(0);

  static void setTest({bool? ramazan, bool? bayram}) {
    if (ramazan != null) testRamazan = ramazan;
    if (bayram != null) testBayram = bayram;
    _testUntil = (testRamazan || testBayram) ? DateTime.now().add(const Duration(minutes: 30)) : null;
    changed.value++;
  }

  /// Testmodus läuft nach 30 Minuten von selbst ab.
  static void tick() {
    if (_testUntil != null && DateTime.now().isAfter(_testUntil!)) setTest(ramazan: false, bayram: false);
  }

  static const _ay = ['Muharrem', 'Safer', 'Rebiulevvel', 'Rebiulahir', 'Cemaziyelevvel', 'Cemaziyelahir',
      'Recep', 'Şaban', 'Ramazan', 'Şevval', 'Zilkade', 'Zilhicce'];

  /// Hicri-Datum: zuerst Diyanet-Tabelle, sonst berechneter Kalender
  static _H? _h(DateTime d) {
    try {
      final s = Diyanet.hicri(d.year, d.month, d.day);
      if (s != null) {
        final p = s.split(' ');
        final mi = _ay.indexOf(p[1]);
        if (mi >= 0) {
          return _H(int.parse(p[0]), mi + 1);
        }
      }
      final h = HijriCalendar.fromDate(DateTime(d.year, d.month, d.day));
      return _H(h.hDay, h.hMonth);
    } catch (_) {
      return null;
    }
  }

  /// Ist an diesem (Berliner) Kalendertag Fastentag?
  static bool fastDay(DateTime d) => testRamazan || (_h(d)?.hMonth == 9);

  /// Ramazan'ın kaçıncı günü (null = kein Ramazan)
  static int? dayNo(DateTime d) {
    if (testRamazan) return 15;
    final h = _h(d);
    return h != null && h.hMonth == 9 ? h.hDay : null;
  }

  /// Ramazan Bayramı: 1.–3. Şevval
  static bool bayram(DateTime d) {
    if (testBayram) return true;
    final h = _h(d);
    return h != null && h.hMonth == 10 && h.hDay <= 3;
  }
}

/// Zweiter Countdown bzw. kombinierte Anzeige im Ramazan.
class FastInfo {
  /// 'iftar' oder 'sahur'
  final String kind;
  final DateTime target;

  /// true = fällt mit dem nächsten Gebet zusammen (nur ein Countdown)
  final bool combined;
  FastInfo(this.kind, this.target, this.combined);

  static FastInfo? of(Status s) {
    final b = s.berlin;
    final todayFast = Ramazan.fastDay(b);
    final tm = b.add(const Duration(days: 1));
    final tomorrowFast = Ramazan.fastDay(DateTime(tm.year, tm.month, tm.day));
    final aksam = s.today['aksam']!;
    switch (s.nextKey) {
      case 'imsak':
        if (s.tomorrow) return tomorrowFast ? FastInfo('sahur', s.nextT, true) : null;
        return todayFast ? FastInfo('sahur', s.nextT, true) : null;
      case 'gunes':
      case 'ogle':
      case 'ikindi':
        return todayFast ? FastInfo('iftar', aksam, false) : null;
      case 'aksam':
        return todayFast ? FastInfo('iftar', aksam, true) : null;
      case 'yatsi':
        if (!tomorrowFast) return null;
        final imsak = Prayer.compute(tm.year, tm.month, tm.day)['imsak']!;
        return FastInfo('sahur', imsak, false);
    }
    return null;
  }

  int secsLeft(DateTime nowUtc) => target.difference(nowUtc).inSeconds.clamp(0, 999999);
}

class _H {
  final int hDay, hMonth;
  _H(this.hDay, this.hMonth);
}
