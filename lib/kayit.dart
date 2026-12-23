import 'dart:async';
import 'dart:ffi';
import 'dart:io';
import 'dart:isolate';
import 'dart:typed_data';

import 'package:ffi/ffi.dart';
import 'package:image/image.dart' as img;
import 'package:timezone/timezone.dart' as tz;

import 'olaylar.dart';
import 'prayer.dart';
import 'reporter.dart';
import 'services.dart';

const _w = 480, _h = 270, _fps = 15, _secs = 10;
const _bw = 20, _bh = 18; // Blockgröße für den Vergleich
const _cols = _w ~/ _bw, _rows = _h ~/ _bh;

/// Ergebnis einer Aufnahme
class KayitSonuc {
  final int frames, maxGapMs;
  final List<String> findings;
  KayitSonuc(this.frames, this.maxGapMs, this.findings);
}

/// Nimmt bei jedem Vakit-Wechsel 10 Sekunden den Bildschirm auf (5 s davor, 5 s danach),
/// sucht selbst nach Flackern und behält nur die letzten Aufnahmen.
class Kayit {
  static bool active = false;
  static String? _done;

  static void start({bool forceSend = false, bool istekTest = false}) {
    // Aufnahme auf Anfrage: Eintrag "🎬 Kayıt iste: <PC-Name>" im Protokoll-Repo
    if (Rep.enabled || istekTest) {
      final pc = istekTest ? 'TEST' : Rep.device;
      Timer.periodic(Duration(seconds: istekTest ? 10 : 90), (_) => _istek(pc));
    }
    Timer.periodic(const Duration(milliseconds: 500), (_) {
      final s = Prayer.status();
      if (s.secsLeft == 15) Olay.peak = 0;
      if (active || s.secsLeft > 5 || s.secsLeft < 1) return;
      final key = '${s.nextKey} ${s.nextT}';
      if (_done == key) return;
      _done = key;
      if (Win.full.value) _run(s.nextKey, s.nextT, forceSend);
    });
  }

  static bool _asking = false;
  static Future<void> _istek(String pc) async {
    // Kurz vor einem Vakit nicht: die automatische Aufnahme hat Vorrang
    if (active || _asking || Prayer.status().secsLeft < 180) return;
    _asking = true;
    try {
      final n = await Rep.recordingRequest(pc);
      if (n == null || active) return;
      if (!Win.full.value) {
        await Rep.answerRequest(n, 'Kayıt yapılmadı: program tam ekranda değil.');
        return;
      }
      await _run('istek', DateTime.now(), false, request: n);
    } finally {
      _asking = false;
    }
  }

  static Future<void> _run(String vakit, DateTime at, bool forceSend, {int? request}) async {
    active = true;
    try {
      final dir = Directory('${Platform.environment['LOCALAPPDATA'] ?? Directory.systemTemp.path}\\NamazVakitleri\\kayit')
        ..createSync(recursive: true);
      final b = tz.TZDateTime.from(at, Prayer.berlin);
      String two(int v) => v.toString().padLeft(2, '0');
      final name = '${b.year}-${two(b.month)}-${two(b.day)}_${two(b.hour)}-${two(b.minute)}_$vakit.avi';
      final path = '${dir.path}\\$name';
      Rep.log('Kayıt başladı: $vakit (öncesinde en uzun çizim: ${Olay.peak} ms)');
      Olay.peak = 0;
      final watch = Timer(const Duration(seconds: _secs), () => Rep.log('Kayıt sırasında en uzun çizim: ${Olay.peak} ms'));
      final r = await Isolate.run(() => kaydet(path)).timeout(const Duration(minutes: 3));
      watch.cancel();
      final clean = r.findings.isEmpty;
      final text = clean ? 'temiz, titreme görülmedi' : 'TİTREME: ${r.findings.join('; ')}';
      Rep.log('Kayıt bitti: $vakit – $text (${r.frames} kare, en uzun ara ${r.maxGapMs} ms)');
      // Nur die letzten 12 Aufnahmen behalten
      final files = dir.listSync().whereType<File>().where((f) => f.path.endsWith('.avi')).toList()
        ..sort((a, c) => a.path.compareTo(c.path));
      for (final f in files.take(files.length > 12 ? files.length - 12 : 0)) {
        f.deleteSync();
      }
      if (request != null) {
        final up = await Rep.uploadRecording(File(path), 'kayit/$name');
        await Rep.answerRequest(request, '$text\n\n${r.frames} kare, en uzun ara ${r.maxGapMs} ms\n\n$up');
      } else {
        await Rep.recording(File(path), name, vakit, text, suspicious: !clean, force: forceSend);
      }
    } catch (e) {
      Rep.log('Kayıt yapılamadı: $e');
      if (request != null) await Rep.answerRequest(request, 'Kayıt yapılamadı: $e');
    } finally {
      active = false;
    }
  }
}

/// Läuft in einem eigenen Isolate, damit die Anzeige nicht stockt.
KayitSonuc kaydet(String path) {
  final u = DynamicLibrary.open('user32.dll'), g = DynamicLibrary.open('gdi32.dll');
  final getDC = u.lookupFunction<IntPtr Function(IntPtr), int Function(int)>('GetDC');
  final releaseDC = u.lookupFunction<Int32 Function(IntPtr, IntPtr), int Function(int, int)>('ReleaseDC');
  final metric = u.lookupFunction<Int32 Function(Int32), int Function(int)>('GetSystemMetrics');
  final createDC = g.lookupFunction<IntPtr Function(IntPtr), int Function(int)>('CreateCompatibleDC');
  final deleteDC = g.lookupFunction<Int32 Function(IntPtr), int Function(int)>('DeleteDC');
  final deleteObj = g.lookupFunction<Int32 Function(IntPtr), int Function(int)>('DeleteObject');
  final select = g.lookupFunction<IntPtr Function(IntPtr, IntPtr), int Function(int, int)>('SelectObject');
  final mode = g.lookupFunction<Int32 Function(IntPtr, Int32), int Function(int, int)>('SetStretchBltMode');
  final flush = g.lookupFunction<Int32 Function(), int Function()>('GdiFlush');
  final dib = g.lookupFunction<IntPtr Function(IntPtr, Pointer<Uint8>, Uint32, Pointer<Pointer<Uint8>>, IntPtr, Uint32),
      int Function(int, Pointer<Uint8>, int, Pointer<Pointer<Uint8>>, int, int)>('CreateDIBSection');
  final blt = g.lookupFunction<
      Int32 Function(IntPtr, Int32, Int32, Int32, Int32, IntPtr, Int32, Int32, Int32, Int32, Uint32),
      int Function(int, int, int, int, int, int, int, int, int, int, int)>('StretchBlt');

  final frames = <Uint8List>[];
  final times = <int>[];
  final sw = metric(0), sh = metric(1);
  final screen = getDC(0), mem = createDC(screen);
  final bi = calloc<Uint8>(40), bits = calloc<Pointer<Uint8>>();
  final hd = ByteData.sublistView(bi.asTypedList(40));
  hd.setUint32(0, 40, Endian.little);
  hd.setInt32(4, _w, Endian.little);
  hd.setInt32(8, -_h, Endian.little);
  hd.setUint16(12, 1, Endian.little);
  hd.setUint16(14, 24, Endian.little);
  final bmp = dib(mem, bi, 0, bits, 0, 0);
  if (screen == 0 || mem == 0 || bmp == 0) throw 'Ekran okunamadı';
  final old = select(mem, bmp);
  mode(mem, 3);
  final clock = Stopwatch()..start();
  try {
    for (var i = 0; i < _fps * _secs; i++) {
      final due = i * 1000 ~/ _fps - clock.elapsedMilliseconds;
      if (due > 0) sleep(Duration(milliseconds: due));
      if (clock.elapsedMilliseconds > _secs * 1000 + 500) break;
      if (blt(mem, 0, 0, _w, _h, screen, 0, 0, sw, sh, 0x00CC0020) == 0) continue;
      flush();
      times.add(clock.elapsedMilliseconds);
      frames.add(Uint8List.fromList(bits.value.asTypedList(_w * _h * 3)));
    }
  } finally {
    select(mem, old);
    deleteObj(bmp);
    deleteDC(mem);
    releaseDC(0, screen);
    calloc.free(bi);
    calloc.free(bits);
  }
  if (frames.length < 20) throw 'çok az kare (${frames.length})';
  var gap = 0;
  for (var i = 1; i < times.length; i++) {
    if (times[i] - times[i - 1] > gap) gap = times[i] - times[i - 1];
  }
  final found = flackernSuchen([for (final f in frames) bloecke(f)], times);
  final jpgs = <Uint8List>[];
  for (final f in frames) {
    final im = img.Image.fromBytes(
        width: _w, height: _h, bytes: f.buffer, numChannels: 3, order: img.ChannelOrder.bgr);
    jpgs.add(img.encodeJpg(im, quality: 60));
    sleep(const Duration(milliseconds: 15)); // schwachen PC schonen
  }
  File(path).writeAsBytesSync(avi(jpgs, frames.length * 1000 ~/ times.last.clamp(1, 1 << 30)));
  return KayitSonuc(frames.length, gap, found);
}

/// Mittlere Helligkeit je Bildblock
List<int> bloecke(Uint8List f) {
  final out = List.filled(_cols * _rows, 0);
  for (var r = 0; r < _rows; r++) {
    for (var c = 0; c < _cols; c++) {
      var sum = 0, n = 0;
      for (var y = r * _bh; y < (r + 1) * _bh; y += 2) {
        for (var x = c * _bw; x < (c + 1) * _bw; x += 2) {
          final p = (y * _w + x) * 3;
          sum += f[p] + f[p + 1] + f[p + 2];
          n += 3;
        }
      }
      out[r * _cols + c] = sum ~/ n;
    }
  }
  return out;
}

/// Flackern = ein Bildteil ändert sich stark und ist kurz darauf (< 0,7 s) wieder wie vorher.
/// Normale Wechsel (Karte wird golden, Countdown) bleiben und zählen nicht.
List<String> flackernSuchen(List<List<int>> b, List<int> t) {
  final out = <String>[];
  for (var i = 1; i < b.length - 1; i++) {
    for (var e = i + 1; e < b.length && t[e] - t[i] < 700; e++) {
      var blocks = 0, top = _rows, bottom = 0;
      for (var k = 0; k < _cols * _rows; k++) {
        final base = b[i - 1][k];
        if ((b[e][k] - base).abs() > 10) continue;
        var all = true;
        for (var j = i; j < e; j++) {
          if ((b[j][k] - base).abs() < 25) all = false;
        }
        if (!all) continue;
        blocks++;
        final r = k ~/ _cols;
        if (r < top) top = r;
        if (r > bottom) bottom = r;
      }
      if (blocks >= 4) {
        final pct = (blocks * 100 / (_cols * _rows)).round();
        final where = top >= _rows - 3 ? 'alt kenar' : (bottom <= 2 ? 'üst kenar' : 'ekranın %$pct\'i');
        out.add('${(t[i] / 1000).toStringAsFixed(1)}. saniyede ${t[e] - t[i]} ms, $where');
        i = e;
        break;
      }
    }
    if (out.length >= 10) break;
  }
  // Länger dunkles Bild
  final means = [for (final f in b) f.reduce((x, y) => x + y) / f.length];
  final med = (List.of(means)..sort())[means.length ~/ 2];
  final dark = means.where((x) => x < med * 0.35).length;
  if (dark > 0) out.add('$dark karede ekran karanlık');
  return out;
}

/// Einfaches AVI (Motion-JPEG)
Uint8List avi(List<Uint8List> jpgs, int fps) {
  if (fps < 1) fps = 1;
  final maxLen = jpgs.fold<int>(0, (a, j) => j.length > a ? j.length : a);
  final movi = BytesBuilder()..add('movi'.codeUnits);
  final idx = BytesBuilder();
  Uint8List u32(List<int> v) {
    final d = ByteData(v.length * 4);
    for (var i = 0; i < v.length; i++) {
      d.setUint32(i * 4, v[i], Endian.little);
    }
    return d.buffer.asUint8List();
  }

  for (final j in jpgs) {
    idx.add('00dc'.codeUnits);
    idx.add(u32([0x10, movi.length, j.length]));
    movi.add('00dc'.codeUnits);
    movi.add(u32([j.length]));
    movi.add(j);
    if (j.length.isOdd) movi.addByte(0);
  }
  List<int> chunk(String id, List<int> data) => [...id.codeUnits, ...u32([data.length]), ...data];
  final avih = u32([1000000 ~/ fps, maxLen * fps, 0, 0x10, jpgs.length, 0, 1, maxLen, _w, _h, 0, 0, 0, 0]);
  final strh = [...'vidsMJPG'.codeUnits, ...u32([0, 0, 0, 1, fps, 0, jpgs.length, maxLen, 0xFFFFFFFF, 0, 0, _w | _h << 16])];
  final strf = [...u32([40, _w, _h, 1 | 24 << 16]), ...'MJPG'.codeUnits, ...u32([_w * _h * 3, 0, 0, 0, 0])];
  final strl = [...'strl'.codeUnits, ...chunk('strh', strh), ...chunk('strf', strf)];
  final hdrl = [...'hdrl'.codeUnits, ...chunk('avih', avih), ...chunk('LIST', strl)];
  final m = movi.takeBytes(), ix = idx.takeBytes();
  final body = BytesBuilder()
    ..add('AVI '.codeUnits)
    ..add(chunk('LIST', hdrl))
    ..add('LIST'.codeUnits)
    ..add(u32([m.length]))
    ..add(m)
    ..add('idx1'.codeUnits)
    ..add(u32([ix.length]))
    ..add(ix);
  final bd = body.takeBytes();
  return (BytesBuilder()
        ..add('RIFF'.codeUnits)
        ..add(u32([bd.length]))
        ..add(bd))
      .takeBytes();
}
