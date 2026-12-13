import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:timezone/timezone.dart' as tz;

/// Diyanet-Jahrestabelle für Vilsbiburg (im Programm eingebaut, kein Internet nötig).
class Diyanet {
  static Map<String, dynamic> _g = {};
  static String? last; // letzter Tag in der Tabelle

  static Future<void> load() async {
    try {
      _g = Map<String, dynamic>.from(jsonDecode(await rootBundle.loadString('assets/diyanet_vakitler.json')));
      final ks = _g.keys.toList()..sort();
      last = ks.isEmpty ? null : ks.last;
    } catch (_) {
      _g = {};
    }
  }

  static String _k(int y, int m, int d) =>
      '$y-${m.toString().padLeft(2, '0')}-${d.toString().padLeft(2, '0')}';

  static bool has(int y, int m, int d) => _g.containsKey(_k(y, m, d));

  /// Hicri-Datum laut Diyanet, z. B. "4 Recep 1448"
  static String? hicri(int y, int m, int d) => _g[_k(y, m, d)]?['hicri'];

  /// Tage, bis die Tabelle endet
  static int daysLeft(DateTime today) {
    if (last == null) return 0;
    final p = last!.split('-').map(int.parse).toList();
    return DateTime.utc(p[0], p[1], p[2]).difference(DateTime.utc(today.year, today.month, today.day)).inDays;
  }

  static const _keys = ['imsak', 'gunes', 'ogle', 'ikindi', 'aksam', 'yatsi'];

  static Map<String, DateTime>? _exact(tz.Location loc, int y, int m, int d) {
    final e = _g[_k(y, m, d)];
    if (e == null) return null;
    final t = (e['t'] as List).cast<String>();
    return {
      for (var i = 0; i < 6; i++)
        _keys[i]: tz.TZDateTime(loc, y, m, d, int.parse(t[i].substring(0, 2)), int.parse(t[i].substring(3))).toUtc(),
    };
  }

  /// Zeiten (UTC) für einen Tag: genau aus der Tabelle, sonst gleicher Tag
  /// eines früheren Jahres (Abweichung meist unter 2 Minuten). null = keine Daten.
  static Map<String, DateTime>? times(tz.Location loc, int y, int m, int d) {
    final ex = _exact(loc, y, m, d);
    if (ex != null) return ex;
    for (var back = 1; back <= 3; back++) {
      final dd = (m == 2 && d == 29) ? 28 : d;
      final old = _exact(loc, y - back, m, dd);
      if (old == null) continue;
      // gleiche UTC-Uhrzeit auf den gewünschten Tag übertragen
      return old.map((k, v) => MapEntry(k, DateTime.utc(y, m, d, v.hour, v.minute)));
    }
    return null;
  }
}
