import 'dart:ui';

import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';

// ---------- Farben (wie Webseite) ----------
const bg = Color(0xFF06140F);

/// Ramazan-Thema: Karten in Nachtblau statt Grün
class Pal {
  static bool blue = false;
  static Color get card => blue ? const Color(0xFF0C1A38) : const Color(0xFF0C2119);
}

const bg2 = Color(0xFF0B2A20);
const gold = Color(0xFFE3BF72);
const gold2 = Color(0xFFB8903F);
const textC = Color(0xFFF4EFE4);
const muted = Color(0x9EF4EFE4);
const line = Color(0x38E3BF72);
const openGreen = Color(0xFF4ADE80);
const closedRed = Color(0xFFF87171);

const goldGradient = LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter, colors: [gold, gold2]);

/// Text in Manrope mit echter Variable-Font-Stärke.
TextStyle manrope(double size, {int w = 400, Color color = textC, double? ls, double? height}) => TextStyle(
      fontFamily: 'Manrope',
      fontFamilyFallback: const ['Amiri'],
      fontSize: size,
      fontVariations: [FontVariation('wght', w.toDouble())],
      fontWeight: FontWeight.values[((w ~/ 100) - 1).clamp(0, 8)],
      color: color,
      letterSpacing: ls,
      height: height,
    );

TextStyle marcellus(double size, {Color color = textC, double? ls}) =>
    TextStyle(fontFamily: 'Marcellus', fontSize: size, color: color, letterSpacing: ls);

TextStyle amiri(double size, {Color color = gold}) => TextStyle(fontFamily: 'Amiri', fontSize: size, color: color);

/// Glas-Karte
BoxDecoration glass({double r = 26, bool elevated = true}) => BoxDecoration(
      color: Pal.card,
      gradient: LinearGradient(
        begin: Alignment.topLeft,
        end: Alignment.bottomRight,
        colors: [Colors.white.withValues(alpha: 0.09), Colors.white.withValues(alpha: 0.03)],
      ),
      borderRadius: BorderRadius.circular(r),
      border: Border.all(color: line),
      boxShadow: elevated
          ? const [BoxShadow(color: Color(0x80000000), blurRadius: 30, offset: Offset(0, 14))]
          : null,
    );

Widget glassBox({required Widget child, double r = 26, bool elevated = true, EdgeInsets? padding}) => Container(
      decoration: glass(r: r, elevated: elevated).copyWith(color: Pal.card),
      clipBehavior: Clip.antiAlias,
      padding: padding,
      child: child,
    );

// ---------- Strich-Icons (Pfade von der Webseite) ----------
String _svg(List<String> paths, {double w = 1.7}) =>
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="#FFFFFF" '
    'stroke-width="$w" stroke-linecap="round" stroke-linejoin="round">'
    '${paths.map((d) => '<path d="$d"/>').join()}</svg>';

class Ic {
  static final gear = _svg(['M9,12a3,3 0 1,0 6,0a3,3 0 1,0 -6,0', 'M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M4.9 19.1L7 17M17 7l2.1-2.1'], w: 1.7);
  static final close = _svg(['M6 6l12 12M18 6L6 18'], w: 1.8);
  static final minimize = _svg(['M5 12h14'], w: 1.8);
  static final expand = _svg(['M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7'], w: 1.7);
  static final shrink = _svg(['M4 14h6v6M20 10h-6V4M10 14l-7 7M14 10l7-7'], w: 1.7);
  static final globe = _svg(['M3,12a9,9 0 1,0 18,0a9,9 0 1,0 -18,0', 'M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18'], w: 1.6);
  static const _moon = 'M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z';
  static final prayer = <String, String>{
    'imsak': _svg([_moon], w: 1.6),
    'gunes': _svg(['M3 18h18M6 18a6 6 0 0 1 12 0M12 6v3M5 11l2 1.5M19 11l-2 1.5'], w: 1.6),
    'ogle': _svg([
      'M8,12a4,4 0 1,0 8,0a4,4 0 1,0 -8,0',
      'M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.5 1.5M17.5 17.5L19 19M5 19l1.5-1.5M17.5 6.5L19 5'
    ], w: 1.6),
    'ikindi': _svg([
      'M8,13a4,4 0 1,0 8,0a4,4 0 1,0 -8,0',
      'M12 4v2M4 13h2M18 13h2M6.3 7.3l1.4 1.4M16.3 8.7l1.4-1.4M3 20h18'
    ], w: 1.6),
    'aksam': _svg(['M3 18h18M7 18a5 5 0 0 1 10 0M12 9V5M9.5 7.5L12 5l2.5 2.5'], w: 1.6),
    'yatsi': _svg([_moon, 'M17 4l.5 1.5L19 6l-1.5.5L17 8l-.5-1.5L15 6l1.5-.5z'], w: 1.6),
  };
}


Widget icon(String svg, {double size = 22, Color color = textC}) => SvgPicture.string(
      svg,
      width: size,
      height: size,
      colorFilter: ColorFilter.mode(color, BlendMode.srcIn),
    );

/// Goldener Trennstrich
Widget goldDivider() => Container(
      width: 120,
      height: 1,
      decoration: const BoxDecoration(
        gradient: LinearGradient(colors: [Colors.transparent, gold, Colors.transparent]),
      ),
    );

/// Sanftes Einblenden von unten
class FadeUp extends StatefulWidget {
  final Widget child;
  final int delayMs;
  const FadeUp({super.key, required this.child, this.delayMs = 0});
  @override
  State<FadeUp> createState() => _FadeUpState();
}

class _FadeUpState extends State<FadeUp> with SingleTickerProviderStateMixin {
  late final AnimationController c = AnimationController(vsync: this, duration: const Duration(milliseconds: 700));
  @override
  void initState() {
    super.initState();
    Future.delayed(Duration(milliseconds: widget.delayMs), () {
      if (mounted) c.forward();
    });
  }

  @override
  void dispose() {
    c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
        animation: c,
        builder: (_, child) {
          final p = Curves.easeOutCubic.transform(c.value);
          return Opacity(opacity: p, child: Transform.translate(offset: Offset(0, (1 - p) * 22), child: child));
        },
        child: widget.child,
      );
}

