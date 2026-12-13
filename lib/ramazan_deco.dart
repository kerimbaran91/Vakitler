import 'dart:math' as m;

import 'package:flutter/material.dart';

import 'theme.dart';

/// Ramazan-Schmuck: hängende Kandile (Laternen), Hilal und funkelnde Sterne.
/// Wird in Entwurfskoordinaten (1920×1080) über die Anzeige gelegt.
class RamazanDeco extends StatefulWidget {
  const RamazanDeco({super.key});
  @override
  State<RamazanDeco> createState() => _RamazanDecoState();
}

class _RamazanDecoState extends State<RamazanDeco> with SingleTickerProviderStateMixin {
  late final AnimationController c = AnimationController(vsync: this, duration: const Duration(seconds: 12))..repeat();

  @override
  void dispose() {
    c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => IgnorePointer(
        child: RepaintBoundary(
          child: AnimatedBuilder(
            animation: c,
            builder: (_, __) => CustomPaint(size: Size.infinite, painter: _DecoPainter(c.value)),
          ),
        ),
      );
}

class _DecoPainter extends CustomPainter {
  final double t; // 0..1, 12 s
  _DecoPainter(this.t);

  // Laternen: x, Schnurlänge, Größe, Phasenversatz
  static const _lanterns = [
    [1090.0, 30.0, 0.78, 0.0],
    [1175.0, 78.0, 1.0, 0.33],
    [1260.0, 18.0, 0.7, 0.66],
    [1345.0, 58.0, 0.88, 0.15],
    [1430.0, 26.0, 0.66, 0.5],
  ];

  static const _stars = [
    [610.0, 26.0, 3.2], [700.0, 60.0, 2.2], [790.0, 18.0, 2.6], [880.0, 48.0, 3.4], [960.0, 14.0, 2.0],
    [1560.0, 22.0, 2.4], [1640.0, 14.0, 3.0], [1700.0, 28.0, 2.2], [1770.0, 12.0, 2.8], [1850.0, 26.0, 2.0],
    [40.0, 24.0, 2.4], [300.0, 18.0, 2.8], [420.0, 50.0, 2.0], [520.0, 14.0, 2.4],
  ];

  @override
  void paint(Canvas canvas, Size size) {
    final s = size.width / 1920; // falls nicht exakt 1920 breit
    canvas.save();
    canvas.scale(s);
    _starsPaint(canvas);
    _crescent(canvas, const Offset(1515, 92), 30);
    for (final l in _lanterns) {
      _lantern(canvas, l[0], l[1], l[2], l[3]);
    }
    canvas.restore();
  }

  void _starsPaint(Canvas canvas) {
    for (var i = 0; i < _stars.length; i++) {
      final st = _stars[i];
      final tw = 0.35 + 0.65 * (0.5 + 0.5 * m.sin((t + i * 0.137) * 2 * m.pi * 2));
      _star(canvas, Offset(st[0], st[1]), st[2] * 2.2, gold.withValues(alpha: 0.85 * tw));
    }
  }

  void _star(Canvas canvas, Offset c, double r, Color col) {
    final p = Path();
    for (var i = 0; i < 8; i++) {
      final a = i * m.pi / 4 - m.pi / 2;
      final rr = i.isEven ? r : r * 0.32;
      final pt = c + Offset(m.cos(a) * rr, m.sin(a) * rr);
      i == 0 ? p.moveTo(pt.dx, pt.dy) : p.lineTo(pt.dx, pt.dy);
    }
    p.close();
    canvas.drawCircle(c, r * 1.6, Paint()..color = col.withValues(alpha: col.a * 0.18));
    canvas.drawPath(p, Paint()..color = col);
  }

  void _crescent(Canvas canvas, Offset c, double r) {
    final glow = Paint()
      ..shader = RadialGradient(colors: [gold.withValues(alpha: 0.35), gold.withValues(alpha: 0)])
          .createShader(Rect.fromCircle(center: c, radius: r * 2.4));
    canvas.drawCircle(c, r * 2.4, glow);
    final moon = Path()..addOval(Rect.fromCircle(center: c, radius: r));
    final cut = Path()..addOval(Rect.fromCircle(center: c + Offset(r * 0.42, -r * 0.18), radius: r * 0.86));
    final cres = Path.combine(PathOperation.difference, moon, cut);
    canvas.drawPath(
        cres,
        Paint()
          ..shader = const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight, colors: [Color(0xFFF7DFA0), gold, gold2])
              .createShader(Rect.fromCircle(center: c, radius: r)));
    _star(canvas, c + Offset(r * 0.62, -r * 0.05), r * 0.34, const Color(0xFFF7DFA0));
  }

  void _lantern(Canvas canvas, double x, double cord, double k, double phase) {
    final swing = m.sin((t + phase) * 2 * m.pi) * 0.045; // ~2.5°
    final flicker = 0.75 + 0.25 * (0.5 + 0.5 * m.sin((t * 5 + phase * 7) * 2 * m.pi));
    canvas.save();
    canvas.translate(x, 0);
    canvas.rotate(swing);
    final line = Paint()
      ..color = gold.withValues(alpha: 0.7)
      ..strokeWidth = 1.6;
    canvas.drawLine(Offset.zero, Offset(0, cord), line);
    canvas.translate(0, cord);
    canvas.scale(k);

    final goldP = Paint()
      ..shader = const LinearGradient(colors: [gold2, Color(0xFFF7DFA0), gold2]).createShader(const Rect.fromLTWH(-30, 0, 60, 120));
    // Ring + Kuppel
    canvas.drawCircle(const Offset(0, 4), 4, Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = 2
      ..color = gold);
    final dome = Path()
      ..moveTo(-18, 26)
      ..quadraticBezierTo(-16, 10, 0, 8)
      ..quadraticBezierTo(16, 10, 18, 26)
      ..close();
    canvas.drawPath(dome, goldP);
    canvas.drawRect(const Rect.fromLTWH(-22, 25, 44, 5), goldP);

    // Glaskörper (sechseckig) mit warmem Licht
    final body = Path()
      ..moveTo(-16, 30)
      ..lineTo(16, 30)
      ..lineTo(26, 58)
      ..lineTo(16, 86)
      ..lineTo(-16, 86)
      ..lineTo(-26, 58)
      ..close();
    canvas.drawCircle(
        const Offset(0, 58),
        58,
        Paint()
          ..shader = RadialGradient(colors: [
            const Color(0xFFFFC766).withValues(alpha: 0.32 * flicker),
            const Color(0xFFFFC766).withValues(alpha: 0),
          ]).createShader(Rect.fromCircle(center: const Offset(0, 58), radius: 58)));
    canvas.drawPath(
        body,
        Paint()
          ..shader = RadialGradient(colors: [
            Color.lerp(const Color(0xFFFFE6A8), const Color(0xFFFFB347), 1 - flicker)!,
            const Color(0xFFE08A2E).withValues(alpha: 0.85),
            const Color(0xFF7A3E12).withValues(alpha: 0.9),
          ], stops: const [0, 0.55, 1])
              .createShader(const Rect.fromLTWH(-26, 30, 52, 56)));
    final frame = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = 2.4
      ..color = gold;
    canvas.drawPath(body, frame);
    // Streben
    canvas.drawLine(const Offset(0, 30), const Offset(0, 86), frame..strokeWidth = 1.4);
    canvas.drawLine(const Offset(-26, 58), const Offset(26, 58), frame);
    // Boden + Spitze
    canvas.drawRect(const Rect.fromLTWH(-18, 86, 36, 5), goldP);
    final tip = Path()
      ..moveTo(-10, 91)
      ..lineTo(10, 91)
      ..lineTo(0, 108)
      ..close();
    canvas.drawPath(tip, goldP);
    canvas.drawCircle(const Offset(0, 111), 3, Paint()..color = gold);
    canvas.restore();
  }

  @override
  bool shouldRepaint(_DecoPainter o) => o.t != t;
}
