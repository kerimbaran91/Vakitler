import 'dart:convert';

import 'package:flutter/services.dart';

import 'i18n.dart';
import 'prayer.dart';

/// Günün Ayeti / Hadisi – gleiche Liste und gleiche Tagesauswahl wie die Cami-App.
class DailyItem {
  final Map<String, dynamic> j;
  DailyItem(this.j);
  String get ar => j['ar'] ?? '';
  String text(String lang) => lang == 'ar' ? '' : (j[lang] ?? j['tr'] ?? '');
  String src(String lang) => j['src_$lang'] ?? j['src_tr'] ?? '';
}

class Daily {
  static List<DailyItem> ayet = [], hadis = [];

  static Future<void> load() async {
    try {
      final j = jsonDecode(await rootBundle.loadString('assets/daily.json'));
      List<DailyItem> list(String k) => ((j[k] as List?) ?? []).map((x) => DailyItem(Map<String, dynamic>.from(x))).toList();
      ayet = list('ayet');
      hadis = list('hadis');
    } catch (_) {}
  }

  static int get _day {
    final b = Prayer.nowBerlin();
    return DateTime.utc(b.year, b.month, b.day).millisecondsSinceEpoch ~/ 86400000;
  }

  static DailyItem? todayAyet() => _fit(ayet, _day);
  static DailyItem? todayHadis() => _fit(hadis, _day + 17);

  /// Für den großen Bildschirm: ab dem Tagesindex den ersten Text nehmen,
  /// der kurz genug ist, um aus der Entfernung gut lesbar zu sein.
  static DailyItem? _fit(List<DailyItem> list, int start) {
    if (list.isEmpty) return null;
    for (var k = 0; k < list.length; k++) {
      final it = list[(start + k) % list.length];
      final txtLen = L.code == 'ar' ? 0 : it.text(L.code).length;
      if (txtLen <= 430 && it.ar.length <= 380) return it;
    }
    return list[start % list.length];
  }
}

