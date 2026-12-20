import 'dart:async';
import 'dart:ui' show FontFeature;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import 'brand.dart';
import 'daily.dart';
import 'i18n.dart';
import 'prayer.dart';
import 'ramazan.dart';
import 'ramazan_deco.dart';
import 'reporter.dart';
import 'services.dart';
import 'theme.dart';
import 'version.dart';

/// Entwurfsgröße: Full-HD. Alles wird passend zum Bildschirm skaliert.
const designW = 1920.0, designH = 1080.0;

class VakitApp extends StatelessWidget {
  const VakitApp({super.key});

  @override
  Widget build(BuildContext context) => ValueListenableBuilder<String>(
        valueListenable: L.lang,
        builder: (_, lang, __) => MaterialApp(
          debugShowCheckedModeBanner: false,
          title: 'Namaz Vakitleri',
          theme: ThemeData(
            brightness: Brightness.dark,
            scaffoldBackgroundColor: bg,
            fontFamily: 'Manrope',
            colorScheme: const ColorScheme.dark(primary: gold, surface: bg2),
          ),
          builder: (ctx, child) => Directionality(
            textDirection: lang == 'ar' ? TextDirection.rtl : TextDirection.ltr,
            child: child!,
          ),
          home: const Screen(),
        ),
      );
}

class Screen extends StatefulWidget {
  const Screen({super.key});
  @override
  State<Screen> createState() => _ScreenState();
}

class _ScreenState extends State<Screen> {
  Timer? timer, mouseTimer;
  bool cursorHidden = false;
  bool showAyet = true;
  int tick = 0;
  final focus = FocusNode();

  @override
  void initState() {
    super.initState();
    timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (!mounted) return;
      Ramazan.tick();
      setState(() {
        tick++;
        // Ayet und Hadis wechseln sich alle 45 Sekunden ab
        if (tick % 45 == 0) showAyet = !showAyet;
      });
    });
    _wakeMouse();
  }

  void _wakeMouse() {
    mouseTimer?.cancel();
    if (cursorHidden) setState(() => cursorHidden = false);
    mouseTimer = Timer(const Duration(seconds: 3), () {
      if (mounted) setState(() => cursorHidden = true);
    });
  }

  @override
  void dispose() {
    timer?.cancel();
    mouseTimer?.cancel();
    focus.dispose();
    super.dispose();
  }

  KeyEventResult _key(FocusNode _, KeyEvent e) {
    if (e is! KeyDownEvent) return KeyEventResult.ignored;
    if (e.logicalKey == LogicalKeyboardKey.escape) {
      Win.setFull(false);
      return KeyEventResult.handled;
    }
    if (e.logicalKey == LogicalKeyboardKey.f11) {
      Win.setFull(!Win.full.value);
      return KeyEventResult.handled;
    }
    return KeyEventResult.ignored;
  }

  @override
  Widget build(BuildContext context) {
    final s = Prayer.status();
    final blue = Ramazan.dayNo(s.berlin) != null || Ramazan.bayram(s.berlin) || FastInfo.of(s) != null;
    Pal.blue = blue;
    return Focus(
      focusNode: focus,
      autofocus: true,
      onKeyEvent: _key,
      child: MouseRegion(
        cursor: cursorHidden ? SystemMouseCursors.none : SystemMouseCursors.basic,
        onHover: (_) => _wakeMouse(),
        child: GestureDetector(
          onDoubleTap: () => Win.setFull(!Win.full.value),
          child: Scaffold(
            body: Stack(fit: StackFit.expand, children: [
              Positioned.fill(
                child: blue
                    ? ColorFiltered(
                        colorFilter: const ColorFilter.mode(Color(0xFF1B3F8F), BlendMode.color),
                        child: const BrandBackground(),
                      )
                    : const BrandBackground(),
              ),
              Positioned.fill(
                child: FittedBox(
                  fit: BoxFit.contain,
                  child: SizedBox(
                    width: designW,
                    height: designH,
                    child: Stack(children: [
                      Positioned.fill(child: _layout(s)),
                      if (blue) const Positioned.fill(child: RamazanDeco()),
                      // Version klein unten rechts – vor Ort ohne Maus ablesbar
                      Positioned(
                        right: 26,
                        bottom: 12,
                        child: Text('v$appVersion', style: manrope(17, w: 600, color: muted.withValues(alpha: 0.75))),
                      ),
                    ]),
                  ),
                ),
              ),
              ValueListenableBuilder<String?>(
                valueListenable: Rep.notice,
                builder: (_, msg, __) => msg == null
                    ? const SizedBox.shrink()
                    : Positioned(
                        left: 0,
                        right: 0,
                        bottom: 40,
                        child: Center(
                          child: Container(
                            padding: const EdgeInsets.symmetric(horizontal: 28, vertical: 14),
                            decoration: BoxDecoration(
                              color: bg.withValues(alpha: 0.95),
                              borderRadius: BorderRadius.circular(40),
                              border: Border.all(color: gold),
                            ),
                            child: Text(msg, style: manrope(22, w: 700, color: gold)),
                          ),
                        ),
                      ),
              ),
              ValueListenableBuilder<String?>(
                valueListenable: Updater.status,
                builder: (_, msg, __) => msg == null
                    ? const SizedBox.shrink()
                    : Positioned.fill(
                        child: Container(
                          color: bg.withValues(alpha: 0.92),
                          alignment: Alignment.center,
                          child: Text(msg, style: manrope(28, w: 600)),
                        ),
                      ),
              ),
            ]),
          ),
        ),
      ),
    );
  }

  Widget _layout(Status s) => Padding(
        padding: const EdgeInsets.fromLTRB(70, 44, 70, 30),
        child: Column(children: [
          SizedBox(height: 150, child: _header(s)),
          const SizedBox(height: 22),
          Container(
            height: 1.5,
            decoration: const BoxDecoration(
              gradient: LinearGradient(colors: [Colors.transparent, gold, Colors.transparent]),
            ),
          ),
          const SizedBox(height: 34),
          SizedBox(
            height: 450,
            child: Row(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Expanded(flex: 9, child: _nextCard(s)),
              const SizedBox(width: 36),
              Expanded(flex: 11, child: Ramazan.bayram(s.berlin) ? _bayramCard() : _dailyCard()),
            ]),
          ),
          const SizedBox(height: 34),
          Expanded(child: _times(s)),
          const SizedBox(height: 18),
          ValueListenableBuilder<bool>(
            valueListenable: Win.full,
            builder: (_, full, __) => Text(
              full ? _note() : '${_note()}   ·   ${L.t('escHint')}',
              textAlign: TextAlign.center,
              style: manrope(19, color: muted),
            ),
          ),
        ]),
      );

  String _note() => switch (Prayer.source) {
        'diyanet' => 'Vakitler: Diyanet İşleri Başkanlığı · Vilsbiburg',
        'diyanet-onceki-yil' => 'Vakitler: Diyanet (geçen yılın tablosu) · 1–2 dk fark olabilir',
        _ => L.t('note'),
      };

  // ---------- Kopfzeile ----------
  Widget _header(Status s) {
    final b = s.berlin;
    String two(int v) => v.toString().padLeft(2, '0');
    return Row(children: [
      const SizedBox(width: 150, child: AnimatedLogo(t: 10000)),
      const SizedBox(width: 30),
      Expanded(
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('بِسْمِ اللّٰهِ الرَّحْمٰنِ الرَّحِيمِ', style: amiri(30)),
            const SizedBox(height: 4),
            Text('Muslimgemeinde Vilsbiburg e.V.',
                textDirection: TextDirection.ltr, style: marcellus(46, ls: 1.2)),
            const SizedBox(height: 2),
            Builder(builder: (_) {
              final rd = Ramazan.dayNo(s.berlin);
              final bay = Ramazan.bayram(s.berlin);
              final extra = bay ? '   ·   Ramazan Bayramı' : (rd != null ? '   ·   Ramazan\'ın $rd. günü' : '');
              return Text('Merkez Camii · ${L.t('title')}$extra', style: manrope(24, w: 600, color: gold));
            }),
          ],
        ),
      ),
      Column(
        mainAxisAlignment: MainAxisAlignment.center,
        crossAxisAlignment: CrossAxisAlignment.end,
        children: [
          Text('${two(b.hour)}:${two(b.minute)}',
              textDirection: TextDirection.ltr,
              style: manrope(92, w: 700, ls: 2, height: 1.0)
                  .copyWith(fontFeatures: const [FontFeature.tabularFigures()])),
          const SizedBox(height: 8),
          Text(L.miladi(b), style: manrope(L.rtl ? 28 : 26, w: 600)),
          Text(L.hicri(b), style: manrope(L.rtl ? 28 : 24, color: gold)),
        ],
      ),
    ]);
  }

  // ---------- Nächstes Gebet ----------
  Widget _nextCard(Status s) {
    final f = FastInfo.of(s);
    final dual = f != null && !f.combined;
    String kicker = L.upper(L.t('next'));
    if (f != null && f.combined) kicker = f.kind == 'iftar' ? 'İFTAR VAKTİ' : 'SAHUR · İMSAK VAKTİ';
    final label = '${L.t(s.nextKey)}${s.tomorrow ? ' · ${L.t('tomorrow')}' : ''}';
    Widget big(String text, double size) => ShaderMask(
          shaderCallback: (r) => const LinearGradient(
            begin: Alignment.topCenter,
            end: Alignment.bottomCenter,
            colors: [Colors.white, Colors.white, gold],
          ).createShader(r),
          child: Text(
            text,
            textDirection: TextDirection.ltr,
            style: manrope(size, w: 700, color: Colors.white, ls: 4, height: 1.05)
                .copyWith(fontFeatures: const [FontFeature.tabularFigures()]),
          ),
        );
    String two(int v) => v.toString().padLeft(2, '0');
    String clk(int sec) => '${two(sec ~/ 3600)}:${two(sec % 3600 ~/ 60)}:${two(sec % 60)}';

    return glassBox(
      r: 36,
      child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
        Row(mainAxisAlignment: MainAxisAlignment.center, children: [
          const _PulseDot(size: 30),
          const SizedBox(width: 14),
          Text(kicker, style: manrope(30, w: 700, color: gold, ls: 6)),
        ]),
        SizedBox(height: dual ? 8 : 14),
        Text('$label  ·  ${Prayer.hm(s.nextT)}', style: marcellus(dual ? 52 : 60)),
        const SizedBox(height: 2),
        Row(mainAxisAlignment: MainAxisAlignment.center, children: [
          Text(L.ar[s.nextKey]!, textDirection: TextDirection.rtl, style: amiri(dual ? 30 : 36)),
          Text('   ·   ', style: manrope(26, color: muted)),
          Text(L.de[s.nextKey]!, style: manrope(dual ? 24 : 28, w: 600, color: muted)),
        ]),
        big(s.clock, dual ? 104 : 140),
        if (!dual) Text(L.t('left'), style: manrope(28, w: 600, color: muted)),
        if (dual) ...[
          const SizedBox(height: 8),
          Container(
            margin: const EdgeInsets.symmetric(horizontal: 40),
            height: 1.5,
            decoration: const BoxDecoration(
              gradient: LinearGradient(colors: [Colors.transparent, gold, Colors.transparent]),
            ),
          ),
          const SizedBox(height: 10),
          Row(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.center, children: [
            Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
              Text(f!.kind == 'iftar' ? 'İFTARA KALAN' : 'SAHURA KALAN', style: manrope(26, w: 800, color: gold, ls: 4)),
              Text(f.kind == 'iftar' ? 'Akşam · ${Prayer.hm(f.target)}' : 'İmsak · ${Prayer.hm(f.target)}',
                  style: manrope(22, w: 600, color: muted)),
            ]),
            const SizedBox(width: 26),
            big(clk(f.secsLeft(s.now)), 66),
          ]),
        ],
      ]),
    );
  }

  // ---------- Bayram ----------
  Widget _bayramCard() => glassBox(
        r: 36,
        padding: const EdgeInsets.all(40),
        child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
          Text('عِيدٌ مُبَارَكٌ', textDirection: TextDirection.rtl, style: amiri(84).copyWith(height: 1.3)),
          const SizedBox(height: 10),
          Text('Ramazan Bayramınız', textAlign: TextAlign.center, style: marcellus(64)),
          Text('Mübarek Olsun', textAlign: TextAlign.center, style: marcellus(64, color: gold)),
          const SizedBox(height: 18),
          Text('Gesegnetes Ramadanfest', style: manrope(30, w: 600, color: muted)),
        ]),
      );

  // ---------- Ayet / Hadis ----------
  Widget _dailyCard() {
    final it = showAyet ? (Daily.todayAyet() ?? Daily.todayHadis()) : (Daily.todayHadis() ?? Daily.todayAyet());
    if (it == null) return const SizedBox.shrink();
    final kicker = L.t(showAyet ? 'ayet' : 'hadis');
    final txt = it.text(L.code);
    return glassBox(
      r: 36,
      padding: const EdgeInsets.fromLTRB(44, 30, 44, 26),
      child: AnimatedSwitcher(
        duration: const Duration(milliseconds: 900),
        child: LayoutBuilder(
          key: ValueKey('${L.code}$showAyet${it.src('tr')}'),
          builder: (_, c) => FittedBox(
            fit: BoxFit.scaleDown,
            alignment: Alignment.center,
            child: SizedBox(
              width: c.maxWidth,
              child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                  Container(width: 50, height: 2, color: gold.withValues(alpha: 0.5)),
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 18),
                    child: Text(kicker, style: manrope(L.rtl ? 36 : 28, w: 700, color: gold, ls: L.rtl ? 0 : 5)),
                  ),
                  Container(width: 50, height: 2, color: gold.withValues(alpha: 0.5)),
                ]),
                if (it.ar.isNotEmpty) ...[
                  const SizedBox(height: 22),
                  Text(it.ar,
                      textAlign: TextAlign.center,
                      textDirection: TextDirection.rtl,
                      style: amiri(L.rtl ? 50 : 42).copyWith(height: 1.65)),
                ],
                if (txt.isNotEmpty) ...[
                  const SizedBox(height: 18),
                  Text(txt, textAlign: TextAlign.center, style: manrope(31, color: textC.withValues(alpha: 0.9), height: 1.45)),
                ],
                const SizedBox(height: 16),
                Text(it.src(L.code), textAlign: TextAlign.center, style: manrope(L.rtl ? 28 : 23, w: 600, color: muted)),
              ]),
            ),
          ),
        ),
      ),
    );
  }

  // ---------- Sechs Gebetszeiten ----------
  Widget _times(Status s) => Row(children: [
        for (var i = 0; i < 6; i++) ...[
          Expanded(child: _cell(Prayer.keys[i], s, i)),
          if (i < 5) const SizedBox(width: 22),
        ],
      ]);

  Widget _cell(String k, Status s, int i) {
    final past = i < s.curIdx || (i == s.curIdx && k == 'gunes');
    final active = i == s.curIdx && k != 'gunes';
    final isNext = k == s.nextKey && !s.tomorrow;
    return AnimatedOpacity(
      duration: const Duration(milliseconds: 600),
      opacity: past ? 0.45 : 1,
      child: Container(
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(30),
          border: Border.all(color: active ? gold : (isNext ? gold.withValues(alpha: 0.55) : line), width: active ? 3 : 1.5),
          gradient: active
              ? LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [gold.withValues(alpha: 0.30), gold.withValues(alpha: 0.08)])
              : LinearGradient(
                  begin: Alignment.topLeft,
                  end: Alignment.bottomRight,
                  colors: [Colors.white.withValues(alpha: 0.08), Colors.white.withValues(alpha: 0.02)]),
          boxShadow: active ? [BoxShadow(color: gold.withValues(alpha: 0.25), blurRadius: 40)] : null,
        ),
        child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
          Text(L.ar[k]!, textDirection: TextDirection.rtl, style: amiri(36, color: gold.withValues(alpha: active ? 1 : 0.85)).copyWith(height: 1.2)),
          FittedBox(
            fit: BoxFit.scaleDown,
            child: Text(L.t(k), style: manrope(40, w: 800, color: active ? gold : textC, height: 1.15)),
          ),
          FittedBox(
            fit: BoxFit.scaleDown,
            child: Text(L.de[k]!, style: manrope(23, w: 600, color: muted, height: 1.3)),
          ),
          const SizedBox(height: 4),
          Text(Prayer.hm(s.today[k]!),
              textDirection: TextDirection.ltr,
              style: manrope(78, w: 800, height: 1.05).copyWith(fontFeatures: const [FontFeature.tabularFigures()])),
        ]),
      ),
    );
  }
}

class _PulseDot extends StatefulWidget {
  final double size;
  const _PulseDot({this.size = 18});
  @override
  State<_PulseDot> createState() => _PulseDotState();
}

class _PulseDotState extends State<_PulseDot> with SingleTickerProviderStateMixin {
  late final AnimationController c = AnimationController(vsync: this, duration: const Duration(seconds: 2))..repeat();
  @override
  void dispose() {
    c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => SizedBox(
        width: widget.size,
        height: widget.size,
        child: AnimatedBuilder(animation: c, builder: (_, __) => CustomPaint(painter: _DotPainter(c.value))),
      );
}

class _DotPainter extends CustomPainter {
  final double p;
  _DotPainter(this.p);
  @override
  void paint(Canvas canvas, Size s) {
    final c = Offset(s.width / 2, s.height / 2);
    final r = s.width / 5;
    canvas.drawCircle(c, r + p * r * 1.7, Paint()..color = gold.withValues(alpha: 0.7 * (1 - p)));
    canvas.drawCircle(c, r, Paint()..color = gold);
  }

  @override
  bool shouldRepaint(_DotPainter o) => o.p != p;
}
