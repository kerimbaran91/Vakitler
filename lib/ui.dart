import 'dart:async';
import 'dart:ui' show FontFeature;

import 'package:flutter/material.dart';
import 'package:window_manager/window_manager.dart';

import 'brand.dart';
import 'daily.dart';
import 'i18n.dart';
import 'prayer.dart';
import 'services.dart';
import 'theme.dart';
import 'version.dart';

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
            scrollbarTheme: ScrollbarThemeData(
              thumbColor: WidgetStatePropertyAll(gold.withValues(alpha: 0.35)),
              thickness: const WidgetStatePropertyAll(5),
              radius: const Radius.circular(4),
            ),
          ),
          builder: (ctx, child) => Directionality(
            textDirection: lang == 'ar' ? TextDirection.rtl : TextDirection.ltr,
            child: child!,
          ),
          home: const Home(),
        ),
      );
}

class Home extends StatefulWidget {
  const Home({super.key});
  @override
  State<Home> createState() => _HomeState();
}

class _HomeState extends State<Home> {
  Timer? timer;

  @override
  void initState() {
    super.initState();
    timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = Prayer.status();
    return Scaffold(
      body: Container(
        decoration: BoxDecoration(border: Border.all(color: gold.withValues(alpha: 0.28))),
        child: Stack(children: [
          ValueListenableBuilder<bool>(
            valueListenable: Win.compact,
            builder: (_, c, __) => Stack(children: [
              Positioned.fill(child: BrandBackground(animate: !c)),
              c ? CompactView(s: s) : BigView(s: s),
            ]),
          ),
          ValueListenableBuilder<String?>(
            valueListenable: Updater.status,
            builder: (_, msg, __) => msg == null
                ? const SizedBox.shrink()
                : Positioned.fill(
                    child: Container(
                      color: bg.withValues(alpha: 0.92),
                      alignment: Alignment.center,
                      child: Column(mainAxisSize: MainAxisSize.min, children: [
                        const SizedBox(width: 26, height: 26, child: CircularProgressIndicator(color: gold, strokeWidth: 2.5)),
                        const SizedBox(height: 14),
                        Text(msg, style: manrope(14, w: 600)),
                      ]),
                    ),
                  ),
          ),
        ]),
      ),
    );
  }
}

// ---------------- Kleine Box ----------------

class CompactView extends StatelessWidget {
  final Status s;
  const CompactView({super.key, required this.s});

  @override
  Widget build(BuildContext context) {
    final keys = Prayer.keys;
    final label = '${L.t(s.nextKey)}${s.tomorrow ? ' · ${L.t('tomorrow')}' : ''}';
    return DragToMoveArea(
      child: GestureDetector(
        onDoubleTap: () => Win.setCompact(false),
        child: Container(
          color: Colors.transparent,
          padding: const EdgeInsets.fromLTRB(14, 10, 10, 10),
          child: Column(children: [
            Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              const SizedBox(width: 54, child: AnimatedLogo(t: 10000)),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(L.upper(L.t('next')), style: manrope(L.rtl ? 12 : 9.5, w: 700, color: gold, ls: L.rtl ? 0 : 2)),
                  const SizedBox(height: 2),
                  Text('$label · ${Prayer.hm(s.nextT)}',
                      maxLines: 1, overflow: TextOverflow.ellipsis, style: marcellus(L.rtl ? 16 : 17)),
                  _clock(s.clock, 30),
                ]),
              ),
              Column(children: [
                _winBtn(Ic.expand, () => Win.setCompact(false)),
                const SizedBox(height: 4),
                _winBtn(Ic.minimize, () => windowManager.hide()),
              ]),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: Container(
                decoration: BoxDecoration(
                  border: Border.all(color: line),
                  borderRadius: BorderRadius.circular(12),
                  color: bg.withValues(alpha: 0.5),
                ),
                clipBehavior: Clip.antiAlias,
                child: Row(children: [
                  for (var i = 0; i < 6; i++) ...[
                    Expanded(child: _miniCell(keys[i], i)),
                    if (i < 5) Container(width: 1, color: line),
                  ],
                ]),
              ),
            ),
          ]),
        ),
      ),
    );
  }

  Widget _miniCell(String k, int i) {
    final past = i < s.curIdx || (i == s.curIdx && k == 'gunes');
    final active = i == s.curIdx && k != 'gunes';
    return Opacity(
      opacity: past ? 0.45 : 1,
      child: Container(
        decoration: BoxDecoration(
          gradient: active
              ? LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [gold.withValues(alpha: 0.24), gold.withValues(alpha: 0.06)])
              : null,
        ),
        alignment: Alignment.center,
        child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
          Text(_short(k), maxLines: 1, overflow: TextOverflow.fade, softWrap: false,
              style: manrope(9.5, w: 600, color: active ? gold : muted)),
          Text(Prayer.hm(s.today[k]!), style: manrope(13, w: 700)),
        ]),
      ),
    );
  }

  String _short(String k) => (L.code == 'de' && k == 'gunes') ? 'Sonne' : L.t(k);
}

// ---------------- Großes Fenster ----------------

class BigView extends StatefulWidget {
  final Status s;
  const BigView({super.key, required this.s});
  @override
  State<BigView> createState() => _BigViewState();
}

class _BigViewState extends State<BigView> with SingleTickerProviderStateMixin {
  late final AnimationController logo =
      AnimationController(vsync: this, duration: const Duration(milliseconds: 2200))..forward();
  final scroll = ScrollController();
  bool settings = false;

  @override
  void dispose() {
    logo.dispose();
    scroll.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.s;
    final a = Daily.todayAyet(), h = Daily.todayHadis();
    return Column(children: [
      _titleBar(),
      Expanded(
        child: Scrollbar(
          controller: scroll,
          child: ListView(
            controller: scroll,
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 22),
            children: [
              if (settings) const SettingsCard(),
              Text('بِسْمِ اللّٰهِ الرَّحْمٰنِ الرَّحِيمِ', textAlign: TextAlign.center, style: amiri(17)),
              const SizedBox(height: 6),
              Center(
                child: SizedBox(
                  width: 112,
                  child: AnimatedBuilder(animation: logo, builder: (_, __) => AnimatedLogo(t: logo.value * 2200)),
                ),
              ),
              const SizedBox(height: 8),
              Text('Muslimgemeinde Vilsbiburg e.V.', textAlign: TextAlign.center, textDirection: TextDirection.ltr, style: marcellus(16, ls: 1)),
              Padding(
                padding: const EdgeInsets.only(top: 3),
                child: Text('${L.t('title')} · ${L.t('city')}', textAlign: TextAlign.center, style: manrope(12.5, color: muted)),
              ),
              const SizedBox(height: 10),
              Center(child: goldDivider()),
              const SizedBox(height: 14),
              _timesCard(s),
              Padding(
                padding: const EdgeInsets.only(top: 10),
                child: Text(L.t('note'), textAlign: TextAlign.center, style: manrope(10.5, color: muted)),
              ),
              if (a != null) ...[const SizedBox(height: 16), DailyCard(kickerKey: 'ayet', item: a)],
              if (h != null) ...[const SizedBox(height: 12), DailyCard(kickerKey: 'hadis', item: h)],
            ],
          ),
        ),
      ),
    ]);
  }

  Widget _titleBar() => SizedBox(
        height: 42,
        child: Row(children: [
          Expanded(
            child: DragToMoveArea(
              child: Container(
                color: Colors.transparent,
                padding: const EdgeInsetsDirectional.only(start: 14),
                alignment: AlignmentDirectional.centerStart,
                child: Text(L.t('title'), style: manrope(12, w: 600, color: muted)),
              ),
            ),
          ),
          _winBtn(Ic.gear, () => setState(() => settings = !settings), active: settings),
          _winBtn(Ic.shrink, () => Win.setCompact(true)),
          _winBtn(Ic.minimize, () => windowManager.hide()),
          _winBtn(Ic.close, () => windowManager.hide()),
          const SizedBox(width: 6),
        ]),
      );

  Widget _timesCard(Status s) {
    final keys = Prayer.keys;
    final label = '${L.t(s.nextKey)}${s.tomorrow ? ' · ${L.t('tomorrow')}' : ''}';
    return glassBox(
      r: 22,
      child: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(18, 14, 18, 10),
          child: Column(children: [
            Row(mainAxisAlignment: MainAxisAlignment.center, children: [
              const PulseDot(),
              const SizedBox(width: 8),
              Text(L.upper(L.t('next')), style: manrope(L.rtl ? 14 : 11, w: 700, color: gold, ls: L.rtl ? 0 : 2.4)),
            ]),
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text('$label · ${Prayer.hm(s.nextT)}', style: marcellus(20)),
            ),
            _clock(s.clock, 40),
            const SizedBox(height: 4),
            Row(children: [
              Expanded(child: Text(L.miladi(s.berlin), style: manrope(11.5, color: muted))),
              Text(L.hicri(s.berlin), style: manrope(11.5, color: muted)),
            ]),
          ]),
        ),
        Container(height: 1, color: line),
        for (var row = 0; row < 2; row++) ...[
          IntrinsicHeight(
            child: Row(children: [
              for (var col = 0; col < 3; col++) ...[
                Expanded(child: _cell(keys[row * 3 + col], s, row * 3 + col)),
                if (col < 2) Container(width: 1, color: line),
              ],
            ]),
          ),
          if (row == 0) Container(height: 1, color: line),
        ],
      ]),
    );
  }

  Widget _cell(String k, Status s, int i) {
    final past = i < s.curIdx || (i == s.curIdx && k == 'gunes');
    final active = i == s.curIdx && k != 'gunes';
    return Opacity(
      opacity: past ? 0.42 : 1,
      child: Container(
        decoration: BoxDecoration(
          gradient: active
              ? LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [gold.withValues(alpha: 0.22), gold.withValues(alpha: 0.06)])
              : null,
          color: active ? null : bg.withValues(alpha: 0.55),
        ),
        padding: const EdgeInsets.symmetric(vertical: 9),
        child: Column(children: [
          icon(Ic.prayer[k]!, size: 16, color: gold.withValues(alpha: 0.75)),
          Padding(
            padding: const EdgeInsets.only(top: 3),
            child: Text(L.t(k), maxLines: 1, overflow: TextOverflow.ellipsis,
                style: manrope(L.rtl ? 13.5 : 11.5, w: 600, color: active ? gold : muted)),
          ),
          Text(Prayer.hm(s.today[k]!), style: manrope(18, w: 700)),
        ]),
      ),
    );
  }
}

// ---------------- Einstellungen ----------------

class SettingsCard extends StatefulWidget {
  const SettingsCard({super.key});
  @override
  State<SettingsCard> createState() => _SettingsCardState();
}

class _SettingsCardState extends State<SettingsCard> {
  bool auto = false;
  String? info;

  @override
  void initState() {
    super.initState();
    Autostart.enabled().then((v) {
      if (mounted) setState(() => auto = v);
    });
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 14),
        child: glassBox(
          r: 18,
          elevated: false,
          padding: const EdgeInsets.fromLTRB(16, 12, 10, 10),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(L.upper(L.t('settings')), style: manrope(11, w: 700, color: gold, ls: L.rtl ? 0 : 2)),
            const SizedBox(height: 8),
            Row(children: [
              Expanded(child: Text(L.t('language'), style: manrope(13.5, w: 600))),
              for (final c in const ['tr', 'de', 'ar'])
                Padding(
                  padding: const EdgeInsetsDirectional.only(start: 6),
                  child: _chip({'tr': 'Türkçe', 'de': 'Deutsch', 'ar': 'العربية'}[c]!, L.code == c, () => Prefs.setLang(c)),
                ),
            ]),
            _switch(L.t('autostart'), auto, (v) async {
              await Autostart.set(v);
              final now = await Autostart.enabled();
              if (mounted) setState(() => auto = now);
            }),
            _switch(L.t('ontop'), Prefs.onTop, (v) async {
              await Win.setOnTop(v);
              if (mounted) setState(() {});
            }),
            _switch(L.t('autoupdate'), Prefs.autoUpdate, (v) async {
              Prefs.autoUpdate = v;
              await Tray.refresh();
              if (mounted) setState(() {});
            }),
            Row(children: [
              Expanded(child: Text('${L.t('version')} $appVersion${info == null ? '' : ' · $info'}', style: manrope(12, color: muted))),
              TextButton(
                onPressed: () async {
                  final started = await Updater.check(force: true);
                  if (!started && mounted) setState(() => info = L.t('uptodate'));
                },
                child: Text(L.t('checkupdate'), style: manrope(12, w: 700, color: gold)),
              ),
            ]),
            Align(
              alignment: AlignmentDirectional.centerEnd,
              child: TextButton(
                onPressed: quitApp,
                child: Text(L.t('quit'), style: manrope(12, w: 700, color: closedRed)),
              ),
            ),
          ]),
        ),
      );

  Widget _switch(String label, bool v, ValueChanged<bool> on) => Row(children: [
        Expanded(child: Text(label, style: manrope(13.5, w: 600))),
        Transform.scale(
          scale: 0.8,
          child: Switch(
            value: v,
            onChanged: on,
            activeThumbColor: bg,
            activeTrackColor: gold,
            inactiveThumbColor: muted,
            inactiveTrackColor: bg2,
          ),
        ),
      ]);

  Widget _chip(String t, bool sel, VoidCallback on) => InkWell(
        onTap: on,
        borderRadius: BorderRadius.circular(20),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
          decoration: BoxDecoration(
            gradient: sel ? goldGradient : null,
            borderRadius: BorderRadius.circular(20),
            border: Border.all(color: sel ? gold : line),
          ),
          child: Text(t, style: manrope(12, w: 700, color: sel ? bg : textC)),
        ),
      );
}

// ---------------- Kleinteile ----------------

Widget _clock(String text, double size) => ShaderMask(
      shaderCallback: (r) => const LinearGradient(
        begin: Alignment.topCenter,
        end: Alignment.bottomCenter,
        colors: [Colors.white, Colors.white, gold],
      ).createShader(r),
      child: Text(
        text,
        textDirection: TextDirection.ltr,
        style: manrope(size, w: 700, color: Colors.white, ls: 1).copyWith(fontFeatures: const [FontFeature.tabularFigures()]),
      ),
    );

Widget _winBtn(String svg, VoidCallback on, {bool active = false}) => _HoverBtn(svg: svg, on: on, active: active);

class _HoverBtn extends StatefulWidget {
  final String svg;
  final VoidCallback on;
  final bool active;
  const _HoverBtn({required this.svg, required this.on, this.active = false});
  @override
  State<_HoverBtn> createState() => _HoverBtnState();
}

class _HoverBtnState extends State<_HoverBtn> {
  bool hover = false;
  @override
  Widget build(BuildContext context) => MouseRegion(
        cursor: SystemMouseCursors.click,
        onEnter: (_) => setState(() => hover = true),
        onExit: (_) => setState(() => hover = false),
        child: GestureDetector(
          onTap: widget.on,
          child: Container(
            width: 30,
            height: 30,
            decoration: BoxDecoration(
              color: hover || widget.active ? gold.withValues(alpha: 0.16) : Colors.transparent,
              borderRadius: BorderRadius.circular(8),
            ),
            alignment: Alignment.center,
            child: icon(widget.svg, size: 15, color: hover || widget.active ? gold : muted),
          ),
        ),
      );
}

class PulseDot extends StatefulWidget {
  const PulseDot({super.key});
  @override
  State<PulseDot> createState() => _PulseDotState();
}

class _PulseDotState extends State<PulseDot> with SingleTickerProviderStateMixin {
  late final AnimationController c = AnimationController(vsync: this, duration: const Duration(seconds: 2))..repeat();
  @override
  void dispose() {
    c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => SizedBox(
        width: 18,
        height: 18,
        child: AnimatedBuilder(animation: c, builder: (_, __) => CustomPaint(painter: _DotPainter(c.value))),
      );
}

class _DotPainter extends CustomPainter {
  final double p;
  _DotPainter(this.p);
  @override
  void paint(Canvas canvas, Size s) {
    final c = Offset(s.width / 2, s.height / 2);
    canvas.drawCircle(c, 3.5 + p * 6, Paint()..color = gold.withValues(alpha: 0.7 * (1 - p)));
    canvas.drawCircle(c, 3.5, Paint()..color = gold);
  }

  @override
  bool shouldRepaint(_DotPainter o) => o.p != p;
}
