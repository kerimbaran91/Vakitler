import 'dart:async';
import 'dart:io';

import 'package:http/http.dart' as http;

import 'prayer.dart';

/// Die Anzeige richtet sich nach der GitHub-Uhrzeit, nicht nach der PC-Uhr.
/// Alle 10 Minuten wird die Zeit aus dem „Date“-Kopf einer Antwort von github.com gelesen.
class Clock {
  static final _samples = <int>[]; // Abweichungen in ms (GitHub − PC)
  static DateTime? lastSync;
  static String? lastError;

  /// Abweichung der PC-Uhr: positiv = PC geht nach
  static Duration get diff => Prayer.net;

  static void start() {
    Future.delayed(const Duration(seconds: 3), sync);
    Timer.periodic(const Duration(minutes: 10), (_) => sync());
  }

  static Future<void> sync() async {
    try {
      final t0 = DateTime.now().toUtc();
      final r = await http
          .head(Uri.parse('https://github.com/'), headers: {'User-Agent': 'NamazVakitleri'})
          .timeout(const Duration(seconds: 15));
      final t1 = DateTime.now().toUtc();
      final h = r.headers['date'];
      if (h == null) return;
      final server = HttpDate.parse(h).add(const Duration(milliseconds: 500)); // Datum hat nur Sekunden
      final local = t0.add(t1.difference(t0) ~/ 2);
      if (t1.difference(t0) > const Duration(seconds: 5)) return; // zu langsame Antwort, ungenau
      _samples.add(server.difference(local).inMilliseconds);
      if (_samples.length > 3) _samples.removeAt(0);
      final sorted = List.of(_samples)..sort();
      final median = sorted[sorted.length ~/ 2];
      // Unter 2 Sekunden: PC-Uhr gilt als genau. Kleine Schwankungen (< 1,5 s) nicht übernehmen,
      // damit Uhr und Countdown nicht hin- und herspringen.
      final target = median.abs() < 2000 ? 0 : median;
      if ((target - Prayer.net.inMilliseconds).abs() >= 1500) Prayer.net = Duration(milliseconds: target);
      lastSync = DateTime.now();
      lastError = null;
    } catch (e) {
      lastError = e.toString();
    }
  }

  /// Text für Berichte
  static String report() {
    if (lastSync == null) return 'GitHub saati alınamadı${lastError == null ? '' : ' ($lastError)'} – PC saati kullanılıyor';
    final ms = _samples.isEmpty ? 0 : _samples.last;
    final s = (ms / 1000).round();
    if (s.abs() < 30) return 'doğru (fark $s sn${Prayer.net == Duration.zero ? '' : ', ekranda düzeltildi'})';
    final a = s.abs();
    final txt = a >= 120 ? '${(a / 60).round()} dk' : '$a sn';
    return '⚠️ PC saati $txt ${s > 0 ? 'geri' : 'ileri'} – ekran GitHub saatini kullanıyor';
  }
}
