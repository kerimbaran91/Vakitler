import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import 'i18n.dart';
import 'prayer.dart';
import 'theme.dart';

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

  static DailyItem? todayAyet() => ayet.isEmpty ? null : ayet[_day % ayet.length];
  static DailyItem? todayHadis() => hadis.isEmpty ? null : hadis[(_day + 17) % hadis.length];
}

class DailyCard extends StatefulWidget {
  final String kickerKey;
  final DailyItem item;
  const DailyCard({super.key, required this.kickerKey, required this.item});
  @override
  State<DailyCard> createState() => _DailyCardState();
}

class _DailyCardState extends State<DailyCard> {
  bool open = false;

  @override
  void didUpdateWidget(DailyCard old) {
    super.didUpdateWidget(old);
    if (old.item != widget.item) open = false;
  }

  @override
  Widget build(BuildContext context) {
    final it = widget.item, lang = L.code;
    final txt = it.text(lang);
    final long = txt.length > 260 || it.ar.length > 220;
    return MouseRegion(
      cursor: long ? SystemMouseCursors.click : MouseCursor.defer,
      child: GestureDetector(
        onTap: long ? () => setState(() => open = !open) : null,
        child: glassBox(
          r: 20,
          elevated: false,
          padding: const EdgeInsets.fromLTRB(18, 16, 18, 14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(mainAxisAlignment: MainAxisAlignment.center, children: [
              Container(width: 22, height: 1, color: gold.withValues(alpha: 0.5)),
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 10),
                child: Text(L.t(widget.kickerKey), style: manrope(lang == 'ar' ? 14 : 11, w: 700, color: gold, ls: lang == 'ar' ? 0 : 2.4)),
              ),
              Container(width: 22, height: 1, color: gold.withValues(alpha: 0.5)),
            ]),
            if (it.ar.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 12),
                child: Text(
                  it.ar,
                  textAlign: TextAlign.center,
                  textDirection: TextDirection.rtl,
                  maxLines: open ? null : (lang == 'ar' ? 7 : 4),
                  overflow: open ? null : TextOverflow.ellipsis,
                  style: amiri(lang == 'ar' ? 21 : 19).copyWith(height: 1.7),
                ),
              ),
            if (txt.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 10),
                child: Text(
                  txt,
                  textAlign: TextAlign.center,
                  maxLines: open ? null : 6,
                  overflow: open ? null : TextOverflow.ellipsis,
                  style: manrope(13.5, color: textC.withValues(alpha: 0.85), height: 1.5),
                ),
              ),
            if (long)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(L.t(open ? 'less' : 'more'), textAlign: TextAlign.center, style: manrope(12, w: 700, color: gold)),
              ),
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(it.src(lang), textAlign: TextAlign.center, style: manrope(11.5, w: 600, color: muted)),
            ),
          ]),
        ),
      ),
    );
  }
}
