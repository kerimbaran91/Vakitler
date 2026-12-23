import 'dart:async';
import 'dart:convert';
import 'dart:ffi';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'package:shared_preferences/shared_preferences.dart';

import 'clock.dart';
import 'diyanet.dart';
import 'olaylar.dart';
import 'prayer.dart';
import 'version.dart';

/// Schlüssel kommt beim Bauen aus dem GitHub-Secret PROTOKOL_TOKEN.
/// Er darf nur im privaten Repo Vakitler-Protokoll Einträge (Issues) anlegen.
const _token = String.fromEnvironment('PROTOKOL_TOKEN');
const _repo = 'kerimbaran91/Vakitler-Protokoll';

/// Protokoll: lokales Log, Fehlermeldungen, Absturz-Erkennung, Tagesbericht um 02:00.
class Rep {
  static late SharedPreferences _p;
  static late Directory _dir;
  static DateTime _started = DateTime.now();
  static final _recent = <String>[]; // letzte Logzeilen im Speicher
  static Timer? _beat, _daily;
  static bool _sendingDaily = false, _ready = false;

  static bool _ci = false;
  static final notice = ValueNotifier<String?>(null);
  static bool get enabled => _token.isNotEmpty && !_ci;
  static String get device => Platform.localHostname;
  static File get _logFile => File('${_dir.path}\\protokol.txt');
  static File get _flag => File('${_dir.path}\\calisiyor.txt');

  // ---------------- Lokales Log ----------------

  static void log(String msg) {
    if (!_ready) return;
    final line = '${DateTime.now().toIso8601String().substring(0, 19)} $msg';
    _recent.add(line);
    if (_recent.length > 80) _recent.removeAt(0);
    try {
      final f = _logFile;
      if (f.existsSync() && f.lengthSync() > 300 * 1024) {
        final old = File('${_dir.path}\\protokol_eski.txt');
        if (old.existsSync()) old.deleteSync();
        f.renameSync(old.path);
      }
      _logFile.writeAsStringSync('$line\n', mode: FileMode.append);
    } catch (_) {}
  }

  /// Bildschirm-Ereignis: notieren und gesammelt melden (höchstens alle 2 Std., 4 pro Tag).
  static Timer? _evTimer;
  static void event(String msg) {
    if (!_ready) return;
    log('👁 $msg');
    _count('st_events');
    if (!enabled || _evTimer != null) return;
    final now = DateTime.now(), day = now.toIso8601String().substring(0, 10);
    final n = _p.getString('ev_day') == day ? (_p.getInt('ev_n') ?? 0) : 0;
    final last = DateTime.tryParse(_p.getString('ev_last') ?? '');
    if (n >= 4 || (last != null && now.difference(last).inMinutes < 120)) return;
    _evTimer = Timer(const Duration(seconds: 90), () async {
      _evTimer = null;
      _p.setString('ev_day', day);
      _p.setInt('ev_n', n + 1);
      _p.setString('ev_last', now.toIso8601String());
      await _issue('👁 Ekran olayı: $msg (v$appVersion)',
          'Titremeye yol açabilecek bir olay görüldü.\n\n${_statusTable(80)}');
    });
  }

  static List<String> _tail(int n) {
    try {
      final lines = _logFile.readAsLinesSync();
      return lines.sublist(lines.length > n ? lines.length - n : 0);
    } catch (_) {
      return _recent.length > n ? _recent.sublist(_recent.length - n) : List.of(_recent);
    }
  }

  // ---------------- Start ----------------

  static Future<void> init(SharedPreferences p, List<String> args) async {
    _p = p;
    _ready = true;
    _ci = args.contains('--ci');
    final base = Platform.environment['LOCALAPPDATA'] ?? Directory.systemTemp.path;
    _dir = Directory('$base\\NamazVakitleri');
    try {
      _dir.createSync(recursive: true);
    } catch (_) {
      _dir = Directory.systemTemp;
    }
    _started = DateTime.now();
    log('Başladı v$appVersion ${args.join(' ')}');
    _count('st_starts');

    // Lief das Programm vorher, ohne sauber beendet zu werden?
    if (_flag.existsSync()) {
      DateTime? last;
      try {
        last = DateTime.tryParse(_flag.readAsStringSync().trim());
      } catch (_) {}
      final boot = _bootTime();
      if (last != null && boot != null && last.isBefore(boot)) {
        log('Önceki kapanış: bilgisayar kapandı veya yeniden başladı (son sinyal $last)');
        _count('st_reboots');
      } else {
        log('Önceki çalışma beklenmedik şekilde sona erdi (son sinyal $last)');
        _count('st_crashes');
        final logTail = _tail(50).join('\n');
        Future.delayed(const Duration(seconds: 30), () {
          _issue('💥 Program çöktü ve yeniden başladı (v$appVersion)',
              'Önceki çalışma düzgün kapanmadı.\n\n- Son sinyal: `$last`\n- Yeniden başlatan: ${args.contains('--watchdog') ? 'bekçi görevi' : (args.contains('--autostart') ? 'Windows açılışı' : 'elle / kurulum')}\n${_info()}\n\n<details><summary>Son 50 satır protokol</summary>\n\n```\n$logTail\n```\n</details>');
        });
      }
    }
    if (args.contains('--report-test')) {
      _ci = false;
      Future.delayed(const Duration(seconds: 3), () => _issue('🧪 Test: protokol bağlantısı çalışıyor (v$appVersion)',
          'Bu kayıt GitHub\'daki derleme sırasında otomatik test için açıldı. Silinebilir.${_info()}'));
    }
    if (_ci) return;
    _checkUpdateResult();
    _heartbeat();
    _beat = Timer.periodic(const Duration(minutes: 1), (_) => _heartbeat());
    _daily = Timer.periodic(const Duration(minutes: 1), (_) => _checkDaily());
    Future.delayed(const Duration(seconds: 60), _checkDaily);
  }

  static void _heartbeat() {
    try {
      _flag.writeAsStringSync(DateTime.now().toIso8601String());
    } catch (_) {}
  }

  /// Beim gewollten Beenden (Çıkış, Update): kein Absturz.
  static void cleanExit(String why) {
    if (!_ready) return;
    log('Kapanıyor: $why');
    _beat?.cancel();
    _daily?.cancel();
    try {
      if (_flag.existsSync()) _flag.deleteSync();
    } catch (_) {}
  }

  static DateTime? _bootTime() {
    try {
      final k = DynamicLibrary.open('kernel32.dll');
      final tick = k.lookupFunction<Uint64 Function(), int Function()>('GetTickCount64');
      return DateTime.now().subtract(Duration(milliseconds: tick()));
    } catch (_) {
      return null;
    }
  }

  // ---------------- Fehler ----------------

  static void error(Object e, StackTrace? st) {
    if (!_ready) return;
    final first = e.toString().split('\n').first.trim();
    final key = first.length > 120 ? first.substring(0, 120) : first;
    log('HATA: $key');
    _count('st_errors');
    // Fehlerliste für den Tagesbericht (max. 10 verschiedene)
    final list = Map<String, int>.from(jsonDecode(_p.getString('st_errlist') ?? '{}'));
    list[key] = (list[key] ?? 0) + 1;
    if (list.length <= 10) _p.setString('st_errlist', jsonEncode(list));

    // Gleiche Meldung höchstens alle 6 Stunden, insgesamt max. 20 pro Tag
    final now = DateTime.now();
    final sent = Map<String, String>.from(jsonDecode(_p.getString('err_sent') ?? '{}'));
    final lastSent = DateTime.tryParse(sent[key] ?? '');
    if (lastSent != null && now.difference(lastSent) < const Duration(hours: 6)) return;
    final day = now.toIso8601String().substring(0, 10);
    var dayCount = _p.getString('err_day') == day ? (_p.getInt('err_day_n') ?? 0) : 0;
    if (dayCount >= 20) return;
    _p.setString('err_day', day);
    _p.setInt('err_day_n', ++dayCount);
    sent.removeWhere((_, v) => now.difference(DateTime.tryParse(v) ?? now) > const Duration(days: 2));
    sent[key] = now.toIso8601String();
    _p.setString('err_sent', jsonEncode(sent));
    final short = first.length > 70 ? '${first.substring(0, 70)}…' : first;
    _issue('⚠️ Hata: $short (v$appVersion)',
        '```\n$e\n```\n\n<details><summary>Stack</summary>\n\n```\n${(st ?? '').toString().split('\n').take(25).join('\n')}\n```\n</details>\n${_info()}\n\n<details><summary>Son 30 satır protokol</summary>\n\n```\n${_tail(30).join('\n')}\n```\n</details>');
  }

  // ---------------- Zähler für den Tagesbericht ----------------

  static void _count(String k, [int by = 1]) {
    if (!_ready) return;
    try {
      _p.setInt(k, (_p.getInt(k) ?? 0) + by);
    } catch (_) {}
  }

  static void offline() => _count('st_offline');

  static void updated(String from, String to) {
    if (!_ready) return;
    final l = _p.getStringList('st_updates') ?? [];
    l.add('$from → $to');
    _p.setStringList('st_updates', l);
  }

  // ---------------- Tagesbericht 02:00 ----------------

  static Future<void> _checkDaily() async {
    if (_sendingDaily || !enabled) return;
    final b = Prayer.nowBerlin();
    final today = '${b.year}-${b.month.toString().padLeft(2, '0')}-${b.day.toString().padLeft(2, '0')}';
    if (_p.getString('lastDaily') == null) {
      // Erster Start: ab jetzt zählen, erster Bericht in der nächsten Nacht
      _p.setString('lastDaily', today);
      _p.setString('st_since', DateTime.now().toIso8601String());
      return;
    }
    if (b.hour < 2 || _p.getString('lastDaily') == today) return;
    // Bei Fehlschlag nur alle 10 Minuten neu versuchen
    final lastTry = DateTime.tryParse(_p.getString('dailyTry') ?? '');
    if (lastTry != null && DateTime.now().difference(lastTry) < const Duration(minutes: 10)) return;
    _p.setString('dailyTry', DateTime.now().toIso8601String());
    _sendingDaily = true;
    try {
      final late = b.hour > 3;
      final ok = await _sendDaily(today, late);
      if (ok) {
        _p.setString('lastDaily', today);
        for (final k in ['st_starts', 'st_errors', 'st_crashes', 'st_reboots', 'st_offline', 'st_events']) {
          _p.remove(k);
        }
        Olay.reset();
        _p.remove('st_errlist');
        _p.remove('st_updates');
        _p.setString('st_since', DateTime.now().toIso8601String());
        log('Günlük rapor gönderildi');
      }
    } finally {
      _sendingDaily = false;
    }
  }

  static Future<bool> _sendDaily(String today, bool late) async {
    int g(String k) => _p.getInt(k) ?? 0;
    final errs = Map<String, int>.from(jsonDecode(_p.getString('st_errlist') ?? '{}'));
    final ups = _p.getStringList('st_updates') ?? [];
    final up = DateTime.now().difference(_started);
    final problems = g('st_errors') + g('st_crashes');
    final left = Diyanet.daysLeft(Prayer.nowBerlin());
    var status = problems == 0 ? '✅ Her şey yolunda' : '⚠️ Dikkat: ${g('st_errors')} hata, ${g('st_crashes')} çökme';
    if (left < 7) status += ' · ⚠️ Diyanet tablosu $left gün sonra bitiyor';
    final since = DateTime.tryParse(_p.getString('st_since') ?? '');
    final rss = (ProcessInfo.currentRss / 1048576).toStringAsFixed(0);
    final maxRss = (ProcessInfo.maxRss / 1048576).toStringAsFixed(0);
    final body = StringBuffer()
      ..writeln('### $status')
      ..writeln()
      ..writeln('**Rapor:** $today${late ? ' (gecikmeli – bilgisayar 02:00\'de kapalıydı)' : ''}')
      ..writeln('**Dönem:** ${since == null ? '-' : since.toIso8601String().substring(0, 16).replaceAll('T', ' ')} → şimdi')
      ..writeln()
      ..writeln('| | |')
      ..writeln('|---|---|')
      ..writeln('| Sürüm | v$appVersion |')
      ..writeln('| Aralıksız çalışma | ${up.inHours} sa ${up.inMinutes % 60} dk |')
      ..writeln('| Başlatma sayısı | ${g('st_starts')} |')
      ..writeln('| Bilgisayar yeniden başladı / kapandı | ${g('st_reboots')} |')
      ..writeln('| Çökme (bekçi yeniden başlattı) | ${g('st_crashes')} |')
      ..writeln('| Hata | ${g('st_errors')} |')
      ..writeln('| İnternet yoktu | ${g('st_offline') == 0 ? 'hiç' : 'yaklaşık ${g('st_offline') * 10} dk'} |')
      ..writeln('| Güncelleme | ${ups.isEmpty ? 'yok' : ups.join(', ')} |')
      ..writeln('| Bellek (program) | $rss MB (en fazla $maxRss MB) |')
      ..writeln('| Vakit kaynağı | ${_kaynak()} |')
      ..writeln('| PC saati | ${Clock.report()} |')
      ..writeln('| Ekran olayı | ${g('st_events')} |')
      ..writeln('| Çizim | ${Olay.report()} |')
      ..writeln(_info(table: true));
    if (errs.isNotEmpty) {
      body.writeln('\n**Hatalar:**');
      errs.forEach((k, v) => body.writeln('- `$k` ×$v'));
    }
    body.writeln('\n**Ekran kartı:**\n```\n${await Olay.gpu()}\n```');
    body.writeln('\n<details><summary>Son 200 satır protokol</summary>\n\n```\n${_tail(200).join('\n')}\n```\n</details>');
    final b = Prayer.nowBerlin();
    const months = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
    final monthKey = '${b.year}-${b.month}';
    final title = '📋 Günlük raporlar – ${months[b.month - 1]} ${b.year}';
    var num = _p.getInt('issue_$monthKey');
    num ??= await _findIssue(title);
    num ??= await _issue(title, 'Bu kayıtta ${months[b.month - 1]} ${b.year} ayının günlük raporları yorum olarak toplanır.');
    if (num == null) return false;
    _p.setInt('issue_$monthKey', num);
    return _comment(num, body.toString());
  }

  static String _kaynak() {
    final b = Prayer.nowBerlin();
    final left = Diyanet.daysLeft(b);
    if (Diyanet.has(b.year, b.month, b.day)) return 'Diyanet tablosu (son gün ${Diyanet.last}, $left gün kaldı)';
    return 'Diyanet tablosu bugünü içermiyor → yedek (geçen yıl / hesaplama)';
  }

  /// Menü: „Protokol gönder“
  static Future<void> manual() async {
    if (!_ready) return;
    notice.value = 'Protokol gönderiliyor…';
    final body = 'Bu protokol programın menüsünden elle gönderildi.\n\n**Ekran kartı:**\n```\n${await Olay.gpu()}\n```\n\n${_statusTable(200)}';
    final n = await _issue('📨 Elle gönderilen protokol (v$appVersion)', body);
    log(n != null ? 'Elle protokol gönderildi #$n' : 'Elle protokol gönderilemedi');
    notice.value = n != null ? 'Protokol gönderildi ✓' : 'Protokol gönderilemedi (internet?)';
    Future.delayed(const Duration(seconds: 5), () => notice.value = null);
  }

  /// Durum tablosu + letzte Protokollzeilen (für Elle-/Update-Berichte)
  static String _statusTable(int lines) {
    int g(String k) => _p.getInt(k) ?? 0;
    final up = DateTime.now().difference(_started);
    return (StringBuffer()
          ..writeln('| | |')
          ..writeln('|---|---|')
          ..writeln('| Sürüm | v$appVersion |')
          ..writeln('| Aralıksız çalışma | ${up.inHours} sa ${up.inMinutes % 60} dk |')
          ..writeln('| Bugün başlatma / çökme / hata | ${g('st_starts')} / ${g('st_crashes')} / ${g('st_errors')} |')
          ..writeln('| Bellek (program) | ${(ProcessInfo.currentRss / 1048576).toStringAsFixed(0)} MB |')
          ..writeln('| Vakit kaynağı | ${_kaynak()} |')
          ..writeln('| PC saati | ${Clock.report()} |')
          ..writeln('| Ekran olayı | ${g('st_events')} |')
          ..writeln('| Çizim | ${Olay.report()} |')
          ..writeln(_info(table: true))
          ..writeln()
          ..writeln('<details><summary>Son $lines satır protokol</summary>\n\n```\n${_tail(lines).join('\n')}\n```\n</details>'))
        .toString();
  }

  // ---------------- Update-Berichte ----------------

  /// Vor dem Start des Installers merken, wohin aktualisiert wird.
  static void updateStarted(String from, String to) {
    if (!_ready) return;
    log('Güncelleme başlıyor: v$from → $to');
    _p.setString('upd_pending', jsonEncode({'from': from, 'to': to, 'at': DateTime.now().toIso8601String()}));
    updated(from, to);
  }

  /// Fehler beim Herunterladen/Starten des Updates (max. 1 Bericht pro Version und Tag)
  static void updateFailed(String to, String reason) {
    if (!_ready) return;
    log('Güncelleme hatası ($to): $reason');
    final key = '$to ${DateTime.now().toIso8601String().substring(0, 10)}';
    if (_p.getString('upd_fail_sent') == key) return;
    _p.setString('upd_fail_sent', key);
    _issue('❌ Güncelleme başarısız: v$appVersion → $to',
        'Güncelleme yapılamadı. Program eski sürümle çalışmaya devam ediyor ve 10 dakika sonra tekrar deneyecek.\n\n**Sebep:** `$reason`\n\n${_statusTable(40)}');
  }

  /// Nach dem Neustart: war das Update erfolgreich?
  static void _checkUpdateResult() {
    final lastVer = _p.getString('lastVersion');
    _p.setString('lastVersion', appVersion);
    final raw = _p.getString('upd_pending');
    if (raw == null) {
      // Sürüm değişti ama bekleyen kayıt yok (eski sürümden ya da elle kurulum)
      if (lastVer != null && lastVer != appVersion) {
        log('Yeni sürüm çalışıyor: v$lastVer → v$appVersion');
        Future.delayed(const Duration(seconds: 20), () => _issue('✅ Güncelleme başarılı: v$lastVer → v$appVersion',
            'Program yeni sürümle başladı.\n\n${_statusTable(40)}'));
      }
      return;
    }
    _p.remove('upd_pending');
    Map<String, dynamic> j;
    try {
      j = jsonDecode(raw);
    } catch (_) {
      return;
    }
    final to = (j['to'] ?? '').toString().replaceAll('v', '');
    final from = (j['from'] ?? '').toString();
    final at = DateTime.tryParse(j['at'] ?? '');
    final secs = at == null ? null : DateTime.now().difference(at).inSeconds;
    if (to == appVersion) {
      log('Güncelleme başarılı: v$from → v$appVersion');
      Future.delayed(const Duration(seconds: 20), () => _issue('✅ Güncelleme başarılı: v$from → v$appVersion',
          'Güncelleme kuruldu ve program yeni sürümle yeniden başladı${secs == null ? '' : ' (ekran yaklaşık $secs saniye kapalıydı)'}.\n\n${_statusTable(40)}'));
    } else {
      log('Güncelleme tamamlanmadı: hedef v$to, çalışan v$appVersion');
      Future.delayed(const Duration(seconds: 20), () => _issue('❌ Güncelleme tamamlanmadı: v$from → v$to',
          'Kurulum başlatıldı ama program hâlâ eski sürümle (v$appVersion) açıldı. Kurulum yarıda kalmış olabilir. Program 10 dakika sonra tekrar deneyecek.\n\n${_statusTable(60)}'));
    }
  }

  static String _info({bool table = false}) {
    final os = Platform.operatingSystemVersion;
    final cpu = Platform.numberOfProcessors;
    if (table) return '| Bilgisayar | $device · $os · $cpu çekirdek |';
    return '\n- Bilgisayar: `$device`\n- Windows: `$os`\n- İşlemci çekirdeği: $cpu\n- Sürüm: v$appVersion\n- Zaman: ${DateTime.now().toIso8601String().substring(0, 19)}';
  }

  // ---------------- GitHub ----------------

  static Map<String, String> get _h => {
        'Authorization': 'Bearer $_token',
        'Accept': 'application/vnd.github+json',
        'User-Agent': 'NamazVakitleri',
        'Content-Type': 'application/json',
      };

  static Future<int?> _issue(String title, String body) async {
    if (!enabled) return null;
    try {
      final r = await http
          .post(Uri.parse('https://api.github.com/repos/$_repo/issues'),
              headers: _h, body: jsonEncode({'title': title, 'body': body}))
          .timeout(const Duration(seconds: 20));
      if (r.statusCode == 201) return jsonDecode(r.body)['number'] as int;
      log('Protokol gönderilemedi: ${r.statusCode}');
    } catch (e) {
      log('Protokol gönderilemedi: $e');
    }
    return null;
  }

  static Future<bool> _comment(int num, String body) async {
    try {
      final r = await http
          .post(Uri.parse('https://api.github.com/repos/$_repo/issues/$num/comments'),
              headers: _h, body: jsonEncode({'body': body}))
          .timeout(const Duration(seconds: 20));
      if (r.statusCode == 201) return true;
      log('Rapor gönderilemedi: ${r.statusCode}');
    } catch (e) {
      log('Rapor gönderilemedi: $e');
    }
    return false;
  }

  static Future<int?> _findIssue(String title) async {
    try {
      final r = await http
          .get(Uri.parse('https://api.github.com/repos/$_repo/issues?state=all&per_page=50'), headers: _h)
          .timeout(const Duration(seconds: 20));
      if (r.statusCode != 200) return null;
      for (final i in jsonDecode(r.body) as List) {
        if (i['title'] == title && i['pull_request'] == null) return i['number'] as int;
      }
    } catch (_) {}
    return null;
  }

  // ---------------- Aufnahmen ----------------

  /// Aufnahme ins private Protokoll-Repo laden: auffällige immer (max. 2 pro Tag),
  /// unauffällige nur zur İkindi-Zeit und nur bis 31.12.2026 (Suche nach dem Flackern).
  static Future<void> recording(File f, String name, String vakit, String text,
      {required bool suspicious, bool force = false}) async {
    if (_token.isEmpty || (_ci && !force)) return;
    final now = DateTime.now(), day = now.toIso8601String().substring(0, 10);
    if (!force) {
      if (suspicious) {
        final n = _p.getString('rec_day') == day ? (_p.getInt('rec_n') ?? 0) : 0;
        if (n >= 2) return;
        _p.setString('rec_day', day);
        _p.setInt('rec_n', n + 1);
      } else if (vakit != 'ikindi' || now.isAfter(DateTime(2027))) {
        return;
      }
    }
    final up = await uploadRecording(f, 'kayit/${force ? 'test-' : ''}$name');
    if (force) return;
    await _issue('🎥 ${suspicious ? 'TİTREME' : 'Temiz'}: $vakit kaydı $day (v$appVersion)', '$text\n\n$up\n\n${_statusTable(80)}');
  }

  static Future<String> uploadRecording(File f, String path) async {
    String up;
    try {
      final r = await http
          .put(Uri.parse('https://api.github.com/repos/$_repo/contents/$path'),
              headers: _h, body: jsonEncode({'message': 'Kayıt $path', 'content': base64Encode(f.readAsBytesSync())}))
          .timeout(const Duration(minutes: 2));
      up = r.statusCode == 201 ? 'video: `$path`' : 'video gönderilemedi (${r.statusCode})';
    } catch (e) {
      up = 'video gönderilemedi ($e)';
    }
    log('Kayıt: $up');
    return up;
  }

  /// Offene Anfrage "🎬 Kayıt iste: <PC>" (höchstens 60 Min. alt, jede nur einmal).
  static Future<int?> recordingRequest(String pc) async {
    try {
      final r = await http
          .get(Uri.parse('https://api.github.com/repos/$_repo/issues?state=open&per_page=10'), headers: _h)
          .timeout(const Duration(seconds: 20));
      if (r.statusCode != 200) return null;
      final now = HttpDate.parse(r.headers['date']!);
      for (final i in jsonDecode(r.body) as List) {
        if (i['title'] != '🎬 Kayıt iste: $pc') continue;
        final n = i['number'] as int;
        if (n <= (_p.getInt('rec_req') ?? 0)) continue;
        if (now.difference(DateTime.parse(i['created_at'] as String)).inMinutes > 60) continue;
        await _p.setInt('rec_req', n); // vor der Aufnahme merken, damit nie eine Schleife entsteht
        log('Kayıt isteği alındı: #$n');
        return n;
      }
    } catch (_) {} // offline: beim nächsten Mal
    return null;
  }

  static Future<void> answerRequest(int n, String text) async {
    await _comment(n, '$text\n\n${_statusTable(80)}');
    try {
      await http
          .patch(Uri.parse('https://api.github.com/repos/$_repo/issues/$n'), headers: _h, body: jsonEncode({'state': 'closed'}))
          .timeout(const Duration(seconds: 20));
    } catch (_) {}
  }

  // ---------------- Bekçi (Aufgabenplanung) ----------------

  /// Legt einmal pro Version eine Windows-Aufgabe an, die alle 5 Minuten
  /// prüft, ob das Programm läuft, und es sonst startet.
  static Future<void> ensureWatchdog() async {
    if (_ci || !_ready) return;
    if (_p.getString('watchdogVer') == appVersion) return;
    try {
      final exe = Platform.resolvedExecutable;
      final r = await Process.run('schtasks', [
        '/Create', '/F', '/SC', 'MINUTE', '/MO', '5',
        '/TN', 'NamazVakitleri Bekci',
        '/TR', '"$exe" --watchdog',
      ]);
      log('Bekçi görevi: ${r.exitCode == 0 ? 'kuruldu' : 'hata ${r.exitCode} ${r.stderr}'}');
      if (r.exitCode == 0) _p.setString('watchdogVer', appVersion);
    } catch (e) {
      log('Bekçi görevi kurulamadı: $e');
    }
  }
}
