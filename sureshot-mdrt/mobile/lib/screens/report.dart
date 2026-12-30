import 'package:flutter/material.dart';

import '../api.dart';
import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import 'voice.dart';

const activities = ['calls', 'prospects', 'meetings', 'presentations', 'policies'];

/// Today's report: tap a tile to add one, or add five to the tile touched last, then send. Unsent taps are kept while the app is open.
class ReportForm extends StatefulWidget {
  const ReportForm({super.key, required this.today, required this.onSaved});
  final Map<String, dynamic> today;
  final Future<void> Function() onSaved;
  @override
  State<ReportForm> createState() => _ReportFormState();
}

class _ReportFormState extends State<ReportForm> {
  late Map<String, num> values;
  final premium = TextEditingController();
  bool busy = false;
  String active = 'calls';

  bool loaded = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!loaded) fill();
    loaded = true;
  }

  @override
  void didUpdateWidget(ReportForm old) {
    super.didUpdateWidget(old);
    if (!identical(old.today, widget.today)) fill();
  }

  /// Starts from what the server has, then puts back any taps not sent yet.
  void fill() {
    final draft = AppScope.of(context).reportDraft;
    values = {
      for (final e in ((widget.today['today_Values'] as Map?) ?? const {}).entries) e.key as String: e.value as num,
      if (draft != null && draft.date == widget.today['today']) for (final k in [...activities, 'premium']) if (draft.values[k] != null) k: draft.values[k]!,
    };
    premium.text = (values['premium'] ?? 0) > 0 ? values['premium']!.round().toString() : '';
  }

  @override
  void dispose() {
    premium.dispose();
    super.dispose();
  }

  String _deadline(BuildContext context) {
    final d = DateTime.tryParse((widget.today['deadline'] as String?) ?? '')?.toLocal();
    return d == null ? '' : TimeOfDay.fromDateTime(d).format(context);
  }

  Future<void> save(AppState s) async {
    setState(() => busy = true);
    final v = {...values, 'premium': num.tryParse(premium.text.replaceAll(',', '')) ?? 0};
    final date = widget.today['today'] as String;
    try {
      final r = await s.api.put('/v1/daily/report', {'date': date, 'values': v});
      final award = r is Map ? r['award'] as Map? : null;
      final won = ((award?['points'] as num?) ?? 0) > 0 ? ' ${s.t('pts.earned', {'n': award!['points']})}' : '';
      final targets = (widget.today['targets'] as Map?) ?? const {};
      final counted = activities.where((k) => ((targets[k] as num?) ?? 0) > 0);
      final hit = counted.isNotEmpty && counted.every((k) => (v[k] ?? 0) >= (targets[k] as num));
      final level = award?['newLevel'] as String?;
      if (mounted) {
        toast(context, (level != null ? s.t('pts.new_level', {'level': s.t('level.$level')}) : hit ? s.t('report.all_hit') : s.t('report.saved', {'time': _deadline(context)})) + won, cue: hit || level != null ? Cue.celebrate : Cue.success);
      }
      s.reportDraft = null;
      await s.dropReport(date);
      s.loadPoints();
      await widget.onSaved();
    } on ApiException catch (e) {
      // Without internet the report waits on the phone and goes out by itself.
      final kept = e.status == 0 && await s.keepReport(date, v);
      if (mounted) toast(context, kept ? s.t('report.kept') : errorText(e, s), cue: kept ? Cue.notify : Cue.error);
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  void change(AppState s, String k, num by) {
    final target = ((widget.today['targets'] as Map?)?[k] as num?) ?? 0, before = values[k] ?? 0;
    Cues.play(target > 0 && before < target && before + by >= target ? Cue.success : Cue.tap);
    setState(() {
      active = k;
      values[k] = ((values[k] ?? 0) + by).clamp(0, 9999);
    });
    keep(s);
  }

  void keep(AppState s) => s.reportDraft = (date: widget.today['today'] as String, values: {...values, 'premium': num.tryParse(premium.text.replaceAll(',', '')) ?? 0});

  bool _same(Map<String, num>? kept) => kept != null && activities.every((k) => (kept[k] ?? 0) == (values[k] ?? 0)) && (kept['premium'] ?? 0) == (num.tryParse(premium.text.replaceAll(',', '')) ?? 0);

  bool get dirty {
    final saved = (widget.today['today_Values'] as Map?) ?? const {};
    return activities.any((k) => (values[k] ?? 0) != (saved[k] ?? 0)) || (num.tryParse(premium.text.replaceAll(',', '')) ?? 0) != (saved['premium'] ?? 0);
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    if (widget.today['reportState'] == 'off') return Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(16), child: Text(s.t('report.off'))));
    final targets = (widget.today['targets'] as Map?) ?? const {};
    final sent = widget.today['reportState'] == 'done' && !dirty;
    final deadline = DateTime.tryParse((widget.today['deadline'] as String?) ?? '')?.toLocal();
    final waiting = dirty && _same(s.waiting[widget.today['today']]);
    final state = waiting ? s.t('report.waiting') : sent ? s.t('cal.reported') : dirty || deadline == null ? (dirty ? s.t('report.unsaved') : '') : s.t('report.closes', {'time': TimeOfDay.fromDateTime(deadline).format(context)});
    final color = bandColor(s.band);
    Widget tile(String k) {
      final v = values[k] ?? 0, target = (targets[k] as num?) ?? 0;
      final fill = target > 0 ? (v / target).clamp(0.0, 1.0).toDouble() : (v > 0 ? 1.0 : 0.0);
      return Semantics(
        button: true,
        label: '+1 ${s.t('act.$k')}. $v${target > 0 ? ' / $target' : ''}',
        excludeSemantics: true,
        child: _Tile(
          key: Key('plus_$k'),
          fill: fill,
          color: color,
          active: active == k,
          onTap: () => change(s, k, 1),
          child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
            Icon(activityIcons[k]!.$1, size: 20, color: activityIcons[k]!.$2),
            Row(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.baseline, textBaseline: TextBaseline.alphabetic, children: [
              Text('$v', style: const TextStyle(fontSize: 21, fontWeight: FontWeight.w800, height: 1.15)),
              if (target > 0) Text('/$target', style: TextStyle(fontSize: 13, fontWeight: FontWeight.w600, color: Colors.grey.shade700)),
            ]),
            Text(s.t('act.$k'), maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600)),
          ]),
        ),
      );
    }

    final money = _Tile(
      fill: premium.text.isEmpty ? 0 : 1, color: color, active: false,
      child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
        Icon(activityIcons['premium']!.$1, size: 20, color: activityIcons['premium']!.$2),
        TextField(
          controller: premium, keyboardType: TextInputType.number, textAlign: TextAlign.center,
          style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800, height: 1.15),
          decoration: const InputDecoration.collapsed(hintText: '0'),
          onChanged: (_) { setState(() {}); keep(s); },
        ),
        Text(s.t('act.premium'), maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600)),
      ]),
    );
    Widget row(List<Widget> cells) => Row(children: [for (final (i, c) in cells.indexed) ...[if (i > 0) const SizedBox(width: 8), Expanded(child: c)]]);
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(12, 0, 12, 12),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          SizedBox(
            height: 46,
            child: Row(children: [
              Expanded(child: Text(s.t('report.title'), style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800))),
              if (sent) const Padding(padding: EdgeInsets.only(right: 4), child: Icon(Icons.check_circle_outline, size: 16, color: Color(0xFF1D7A3A))),
              Text(state, style: TextStyle(fontSize: 13, fontWeight: FontWeight.w600, color: sent ? const Color(0xFF1D7A3A) : Colors.grey.shade700)),
              if (s.on('voice_reporting'))
                IconButton(
                  tooltip: s.t('more.voice'), icon: const Icon(Icons.mic_none), color: color,
                  onPressed: () async {
                    await Navigator.of(context).push(MaterialPageRoute(builder: (_) => const VoiceScreen()));
                    await widget.onSaved();
                  },
                ),
            ]),
          ),
          row([tile('calls'), tile('prospects'), tile('meetings')]),
          const SizedBox(height: 8),
          row([tile('presentations'), tile('policies'), money]),
          const SizedBox(height: 8),
          Row(children: [
            OutlinedButton(
              key: const Key('minus'), style: _small, onPressed: (values[active] ?? 0) <= 0 ? null : () => change(s, active, -1),
              child: Icon(Icons.remove, semanticLabel: '-1 ${s.t('act.$active')}'),
            ),
            const SizedBox(width: 8),
            OutlinedButton(key: const Key('plus5'), style: _small, onPressed: () => change(s, active, 5), child: Row(children: [const Text('+5 '), Icon(activityIcons[active]!.$1, size: 18, semanticLabel: s.t('act.$active'))])),
            const SizedBox(width: 8),
            Expanded(child: FilledButton(
              onPressed: busy || sent || waiting ? null : () => save(s),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48), backgroundColor: color),
              child: Text(sent ? s.t('common.saved') : s.t('report.save')),
            )),
          ]),
        ]),
      ),
    );
  }

  static final _small = OutlinedButton.styleFrom(minimumSize: const Size(52, 48), padding: const EdgeInsets.symmetric(horizontal: 12));
}

/// A tile that fills from the bottom as the day's target is reached.
class _Tile extends StatelessWidget {
  const _Tile({super.key, required this.fill, required this.color, required this.active, required this.child, this.onTap});
  final double fill;
  final Color color;
  final bool active;
  final Widget child;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Material(
        color: Colors.white,
        clipBehavior: Clip.antiAlias,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12), side: BorderSide(color: active ? color : const Color(0xFFDCDCD8), width: 1.5)),
        child: InkWell(
          onTap: onTap,
          child: SizedBox(
            height: 72,
            child: Stack(children: [
              Align(alignment: Alignment.bottomCenter, child: AnimatedFractionallySizedBox(
                duration: const Duration(milliseconds: 250), widthFactor: 1, heightFactor: fill,
                child: ColoredBox(color: fill >= 1 ? const Color(0xFFD6F0DE) : color.withValues(alpha: 0.13)),
              )),
              Center(child: child),
            ]),
          ),
        ),
      );
}
