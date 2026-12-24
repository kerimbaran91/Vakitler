import 'dart:io';
import 'package:flutter_test/flutter_test.dart';
import 'package:timezone/data/latest.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;
import 'package:vakitler/daily.dart';
import 'package:vakitler/diyanet.dart';
import 'package:vakitler/i18n.dart';
import 'package:vakitler/prayer.dart';
import 'package:vakitler/ramazan.dart';

// Gibt dieselben Zeilen aus wie das C#-Programm mit --dump (Vergleich alt/neu)
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  test('dump', () async {
    tzdata.initializeTimeZones();
    await Daily.load();
    await Diyanet.load();
    final o = StringBuffer();
    for (var i = 0;; i++) {
      final u = DateTime.utc(2026, 1, 1 + i);
      if (u.year >= 2034) break;
      final d = DateTime(u.year, u.month, u.day);
      final t = Prayer.compute(d.year, d.month, d.day);
      final src = Prayer.source;
      final c = Prayer.calc(d.year, d.month, d.day);
      String two(int v) => v.toString().padLeft(2, '0');
      // Tagestext: Uhr auf 12:00 Berlin dieses Tages stellen
      Prayer.offset = tz.TZDateTime(Prayer.berlin, d.year, d.month, d.day, 12).difference(tz.TZDateTime.now(Prayer.berlin));
      final a = Daily.todayAyet(), h2 = Daily.todayHadis();
      Prayer.offset = Duration.zero;
      o.write('${d.year}-${two(d.month)}-${two(d.day)} $src ${Prayer.keys.map((k) => Prayer.hm(t[k]!)).join(',')} ${Prayer.keys.map((k) => Prayer.hm(c[k]!)).join(',')} ${L.hicri(d)} ${L.miladi(d)} ${Ramazan.dayNo(d) ?? '-'} ${Ramazan.bayram(d) ? 1 : 0} ${a?.src('tr')}|${h2?.src('tr')}\n');
      for (var h = 0; h < 24; h += 3) {
        final now = DateTime.utc(d.year, d.month, d.day, h, 17, 5);
        final s = _status(now);
        final f = FastInfo.of(s);
        o.write('  $h ${s.nextKey} ${s.curIdx} ${s.tomorrow ? 1 : 0} ${s.clock} ${f == null ? '-' : '${f.kind} ${f.combined ? 1 : 0} ${f.secsLeft(s.now)}'}\n');
      }
    }
    File('dump_dart.txt').writeAsStringSync(o.toString());
  }, timeout: const Timeout(Duration(minutes: 10)));
}

// Gleicher Ablauf wie Prayer.status(), nur mit vorgegebener Zeit
Status _status(DateTime now) {
  final b = tz.TZDateTime.from(now, Prayer.berlin);
  final today = Prayer.forBerlinDate(b);
  final n = Prayer.keys.indexWhere((k) => today[k]!.isAfter(now));
  final cur = n == -1 ? 5 : n - 1;
  if (n == -1) {
    final tm = b.add(const Duration(days: 1));
    return Status(b, today, 'imsak', Prayer.compute(tm.year, tm.month, tm.day)['imsak']!, cur, true, now);
  }
  return Status(b, today, Prayer.keys[n], today[Prayer.keys[n]]!, cur, false, now);
}
