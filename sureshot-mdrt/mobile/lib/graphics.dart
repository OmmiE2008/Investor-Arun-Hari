import 'dart:math' as math;

import 'package:flutter/material.dart';

import 'app_state.dart' show bandColor;

/// The look: soft ink on a quiet ground. Colours are muted on purpose, because people look at this many times a day. The performance colour is the only accent.
const ink = Color(0xFF2A2D2C), quiet = Color(0xFF666A68), pearl = Color(0xFFF6F6F4), line = Color(0xFFECECE8);
const display = 'RedHatDisplay';

/// The pale ground behind the score.
Color bandDeep(String band) => switch (band) { 'amber' => const Color(0xFFF5EBD9), 'red' => const Color(0xFFF5E5E5), _ => const Color(0xFFE3EEE7) };
Color bandGlow(String band) => switch (band) { 'amber' => const Color(0xFFFCF7EE), 'red' => const Color(0xFFFCF4F4), _ => const Color(0xFFF1F7F3) };
Color bandAction(String band) => switch (band) { 'amber' => const Color(0xFF8A6128), 'red' => const Color(0xFF985061), _ => const Color(0xFF34705A) };
Color ringColor(String band) => switch (band) { 'amber' => const Color(0xFFBF8B3E), 'red' => const Color(0xFFC0707C), _ => const Color(0xFF4A9073) };

/// A field without a box, for a number inside a row.
InputDecoration bare(TextStyle hint) => InputDecoration(isCollapsed: true, filled: false, hintText: '0', hintStyle: hint, border: InputBorder.none, enabledBorder: InputBorder.none, focusedBorder: InputBorder.none);

ThemeData appTheme(String band) {
  final accent = bandColor(band), action = bandAction(band);
  final shape = RoundedRectangleBorder(borderRadius: BorderRadius.circular(14));
  final base = ThemeData(
    useMaterial3: true,
    fontFamily: 'RedHatText',
    fontFamilyFallback: const ['Roboto'],
    textTheme: const TextTheme(bodyLarge: TextStyle(letterSpacing: 0), bodyMedium: TextStyle(letterSpacing: 0), bodySmall: TextStyle(letterSpacing: 0), titleMedium: TextStyle(letterSpacing: 0), titleSmall: TextStyle(letterSpacing: 0), labelLarge: TextStyle(letterSpacing: 0), labelMedium: TextStyle(letterSpacing: 0), labelSmall: TextStyle(letterSpacing: 0)),
    colorScheme: ColorScheme.fromSeed(seedColor: accent, primary: accent, surface: pearl, onSurface: ink, surfaceContainerHigh: Colors.white, surfaceContainerLow: Colors.white, secondaryContainer: line, onSecondaryContainer: ink),
    scaffoldBackgroundColor: pearl,
  );
  return base.copyWith(
    cardTheme: CardThemeData(color: Colors.white, elevation: 0, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20))),
    appBarTheme: const AppBarTheme(backgroundColor: pearl, scrolledUnderElevation: 0, centerTitle: false, titleTextStyle: TextStyle(fontFamily: display, fontSize: 21, fontWeight: FontWeight.w700, color: ink)),
    filledButtonTheme: FilledButtonThemeData(style: FilledButton.styleFrom(backgroundColor: action, foregroundColor: Colors.white, shape: shape, textStyle: const TextStyle(fontFamily: 'RedHatText', fontSize: 15, fontWeight: FontWeight.w600))),
    outlinedButtonTheme: OutlinedButtonThemeData(style: OutlinedButton.styleFrom(foregroundColor: ink, side: const BorderSide(color: Color(0xFFE6E6E2)), shape: shape)),
    inputDecorationTheme: InputDecorationTheme(filled: true, fillColor: Colors.white, border: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: Color(0xFFE6E6E2))), enabledBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: Color(0xFFE6E6E2)))),
    dividerTheme: const DividerThemeData(color: line, thickness: 1),
    chipTheme: base.chipTheme.copyWith(backgroundColor: Colors.white, selectedColor: action, side: BorderSide.none, showCheckmark: false, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
      labelStyle: WidgetStateTextStyle.resolveWith((st) => TextStyle(fontFamily: 'RedHatText', fontSize: 14, fontWeight: FontWeight.w500, color: st.contains(WidgetState.selected) ? Colors.white : ink))),
    progressIndicatorTheme: ProgressIndicatorThemeData(color: accent, linearTrackColor: line),
    navigationBarTheme: NavigationBarThemeData(
      backgroundColor: Colors.white, elevation: 0, indicatorColor: Colors.transparent, height: 64,
      iconTheme: WidgetStateProperty.resolveWith((st) => IconThemeData(size: 24, color: st.contains(WidgetState.selected) ? accent : quiet)),
      labelTextStyle: WidgetStateProperty.resolveWith((st) => TextStyle(fontFamily: 'RedHatText', fontSize: 12, fontWeight: st.contains(WidgetState.selected) ? FontWeight.w700 : FontWeight.w500, color: st.contains(WidgetState.selected) ? ink : quiet)),
    ),
  );
}

/// The score as a watch face: 100 marks, one lit for each point, and a pointer where the next colour starts.
class ScoreDial extends StatelessWidget {
  const ScoreDial({super.key, required this.score, required this.word, required this.lit, required this.label, this.next, this.size = 176});
  final int? score;
  final int? next;
  final String word, label;
  final Color lit;
  final double size;

  @override
  Widget build(BuildContext context) => Semantics(
        label: '$label: ${score ?? '–'}. $word',
        excludeSemantics: true,
        child: SizedBox.square(
          dimension: size,
          child: CustomPaint(
            painter: _DialPainter(score ?? 0, next, lit),
            child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
              Text('${score ?? '–'}', style: TextStyle(fontFamily: display, fontSize: size * 0.33, height: 1.05, fontWeight: FontWeight.w500, letterSpacing: -1.5, color: ink)),
              SizedBox(width: size * 0.62, child: Text(word, textAlign: TextAlign.center, maxLines: 2, style: const TextStyle(fontSize: 12.5, height: 1.15, color: quiet))),
            ]),
          ),
        ),
      );
}

class _DialPainter extends CustomPainter {
  _DialPainter(this.score, this.next, this.lit);
  final int score;
  final int? next;
  final Color lit;

  @override
  void paint(Canvas canvas, Size size) {
    final c = size.center(Offset.zero), r = size.width / 2;
    void mark(num at, double from, double to, Color color, double width) {
      final a = 2 * math.pi * at / 100 - math.pi / 2, d = Offset(math.cos(a), math.sin(a));
      canvas.drawLine(c + d * from, c + d * to, Paint()..color = color..strokeWidth = width..strokeCap = StrokeCap.round);
    }
    for (var i = 0; i < 100; i++) {
      mark(i, r * 0.87, r * 0.985, i < score ? lit : lit.withValues(alpha: 0.26), 1.8);
    }
    if (next != null) mark(next!, r * 0.8, r, ink, 2.8);
  }

  @override
  bool shouldRepaint(_DialPainter old) => old.score != score || old.next != next || old.lit != lit;
}

/// Plain word tabs on one quiet track.
class SegTabs extends StatelessWidget {
  const SegTabs({super.key, required this.labels, required this.index, required this.onTap});
  final List<String> labels;
  final int index;
  final ValueChanged<int> onTap;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.all(4),
        decoration: BoxDecoration(color: const Color(0xFFECECE8), borderRadius: BorderRadius.circular(14)),
        child: Row(children: [
          for (final (i, l) in labels.indexed)
            Expanded(child: Semantics(selected: i == index, button: true, child: Material(
              color: i == index ? Colors.white : Colors.transparent,
              borderRadius: BorderRadius.circular(11),
              child: InkWell(borderRadius: BorderRadius.circular(11), onTap: () => onTap(i), child: SizedBox(height: 42, child: Center(child: Padding(padding: const EdgeInsets.symmetric(horizontal: 4), child: FittedBox(fit: BoxFit.scaleDown, child: Text(l, maxLines: 1, style: TextStyle(fontSize: 14, fontWeight: i == index ? FontWeight.w600 : FontWeight.w500, color: i == index ? ink : quiet))))))),
            ))),
        ]),
      );
}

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
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [Expanded(child: Text(s.label)), Text(s.value, style: const TextStyle(fontWeight: FontWeight.w600))]),
            const SizedBox(height: 6),
            ClipRRect(borderRadius: BorderRadius.circular(3), child: LinearProgressIndicator(value: math.max(0.03, s.yearly / top), minHeight: 6)),
          ]),
        ),
    ]);
  }
}

/// A big icon with a short name under it.
class IconLink extends StatelessWidget {
  const IconLink({super.key, required this.icon, required this.label, required this.onTap});
  final IconData icon;
  final String label;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 10, horizontal: 4),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Container(width: 46, height: 46, decoration: BoxDecoration(color: const Color(0xFFF1F1EE), borderRadius: BorderRadius.circular(15)), child: Icon(icon, color: ink, size: 23)),
            const SizedBox(height: 7),
            Text(label, textAlign: TextAlign.center, maxLines: 2, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w500, height: 1.2, letterSpacing: 0)),
          ]),
        ),
      );
}

/// Three icons to a row, each row as tall as its longest name.
class IconGrid extends StatelessWidget {
  const IconGrid({super.key, required this.items});
  final List<IconLink> items;

  @override
  Widget build(BuildContext context) => Column(children: [
        for (var i = 0; i < items.length; i += 3)
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            for (var j = i; j < i + 3; j++) Expanded(child: j < items.length ? items[j] : const SizedBox()),
          ]),
      ]);
}

/// "Fit to screen": the whole app is sized to the phone, a little smaller on a small one and a little larger on a big one.
class FitToScreen extends StatelessWidget {
  const FitToScreen({super.key, required this.child});

  /// The switch in Settings, kept on this phone.
  static final on = ValueNotifier(true);
  final Widget child;

  static double scale(Size s) => s.width >= 560 || s.width > s.height ? 1 : math.min(s.width / 390, s.height / 800).clamp(0.92, 1.12).toDouble();

  @override
  Widget build(BuildContext context) {
    final m = MediaQuery.of(context);
    return ValueListenableBuilder(valueListenable: on, builder: (context, on, _) {
      final z = on ? scale(m.size) : 1.0;
      return FittedBox(
      fit: BoxFit.fill,
      child: SizedBox(
        width: m.size.width / z, height: m.size.height / z,
        child: MediaQuery(data: m.copyWith(size: m.size / z, padding: m.padding / z, viewPadding: m.viewPadding / z, viewInsets: m.viewInsets / z), child: child),
      ),
    );
    });
  }
}
