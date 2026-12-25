import 'dart:math' as math;

import 'package:flutter/material.dart';

/// Deep ground and light ring colours for the score card, one set per performance band.
Color bandDeep(String band) => switch (band) { 'amber' => const Color(0xFF6E3C00), 'red' => const Color(0xFF72091D), _ => const Color(0xFF0D4A26) };
Color bandTint(String band) => switch (band) { 'amber' => const Color(0xFFFDF5E8), 'red' => const Color(0xFFFDF1F3), _ => const Color(0xFFEEF6F0) };
Color ringColor(String band) => switch (band) { 'amber' => const Color(0xFFFFC35C), 'red' => const Color(0xFFFFA3B0), _ => const Color(0xFF7FE3A4) };

const activityIcons = <String, (IconData, Color)>{
  'calls': (Icons.phone_outlined, Color(0xFF2457C5)),
  'prospects': (Icons.person_add_alt, Color(0xFF6A3FC9)),
  'meetings': (Icons.handshake_outlined, Color(0xFF0F7A70)),
  'presentations': (Icons.co_present_outlined, Color(0xFFA15C00)),
  'policies': (Icons.description_outlined, Color(0xFF1D7A3A)),
  'premium': (Icons.currency_rupee, Color(0xFFC8102E)),
};

typedef Ring = ({double percent, Color color});

/// The Sureshot target: one ring per measure, with the value as the bullseye.
class RingChart extends StatelessWidget {
  const RingChart({super.key, required this.rings, required this.center, required this.track, required this.label, this.size = 116, this.stroke = 6, this.textColor = Colors.white, this.fontSize = 24});
  final List<Ring> rings;
  final String center, label;
  final Color track, textColor;
  final double size, stroke, fontSize;

  @override
  Widget build(BuildContext context) => Semantics(
        label: '$label: $center',
        excludeSemantics: true,
        child: SizedBox.square(
          dimension: size,
          child: CustomPaint(
            painter: _RingPainter(rings, track, stroke),
            child: Center(child: Text(center, style: TextStyle(fontSize: fontSize, fontWeight: FontWeight.w800, color: textColor))),
          ),
        ),
      );
}

class _RingPainter extends CustomPainter {
  _RingPainter(this.rings, this.track, this.stroke);
  final List<Ring> rings;
  final Color track;
  final double stroke;

  @override
  void paint(Canvas canvas, Size size) {
    final c = size.center(Offset.zero);
    for (var i = 0; i < rings.length; i++) {
      final r = size.width / 2 - stroke / 2 - i * (stroke + 2);
      final p = Paint()..style = PaintingStyle.stroke..strokeWidth = stroke..strokeCap = StrokeCap.round;
      canvas.drawCircle(c, r, p..color = track);
      final f = (rings[i].percent / 100).clamp(0.0, 1.0);
      if (f > 0) canvas.drawArc(Rect.fromCircle(center: c, radius: r), -math.pi / 2, 2 * math.pi * f, false, p..color = rings[i].color);
    }
  }

  @override
  bool shouldRepaint(_RingPainter old) => old.rings != rings || old.track != track;
}

/// From new names to closed policies. The bars share one yearly scale.
class Funnel extends StatelessWidget {
  const Funnel({super.key, required this.steps});
  final List<({String code, String label, String value, num yearly})> steps;

  @override
  Widget build(BuildContext context) {
    final top = steps.fold<num>(1, (a, s) => math.max(a, s.yearly));
    return Column(children: [
      for (final s in steps)
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 5),
          child: Row(children: [
            Icon(activityIcons[s.code]!.$1, color: activityIcons[s.code]!.$2),
            const SizedBox(width: 12),
            Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Row(children: [Expanded(child: Text(s.label)), Text(s.value, style: const TextStyle(fontWeight: FontWeight.bold))]),
              const SizedBox(height: 4),
              ClipRRect(borderRadius: BorderRadius.circular(5), child: LinearProgressIndicator(value: math.max(0.03, s.yearly / top), minHeight: 10, color: activityIcons[s.code]!.$2, backgroundColor: const Color(0xFFEEECEA))),
            ])),
          ]),
        ),
    ]);
  }
}

/// A big icon with a short name under it.
class IconLink extends StatelessWidget {
  const IconLink({super.key, required this.icon, required this.label, required this.color, required this.onTap});
  final IconData icon;
  final String label;
  final Color color;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 6, horizontal: 2),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Container(width: 44, height: 44, decoration: BoxDecoration(color: color.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(13)), child: Icon(icon, color: color)),
            const SizedBox(height: 4),
            Text(label, textAlign: TextAlign.center, maxLines: 2, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600, height: 1.2, letterSpacing: 0)),
          ]),
        ),
      );
}

/// Four icons to a row, each row as tall as its longest name.
class IconGrid extends StatelessWidget {
  const IconGrid({super.key, required this.items});
  final List<IconLink> items;

  @override
  Widget build(BuildContext context) => Column(children: [
        for (var i = 0; i < items.length; i += 4)
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            for (var j = i; j < i + 4; j++) Expanded(child: j < items.length ? items[j] : const SizedBox()),
          ]),
      ]);
}
