import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api.dart';
import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import 'business.dart';
import 'voice.dart';

const activities = ['calls', 'prospects', 'meetings', 'presentations', 'policies'];

/// Today's report: one row for each activity. Tap plus to add one or tap the number to type it, then send. Unsent taps are kept while the app is open.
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
  final typed = {for (final k in activities) k: TextEditingController()};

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
    for (final k in activities) {
      typed[k]!.text = '${(values[k] ?? 0).round()}';
    }
  }

  @override
  void dispose() {
    premium.dispose();
    for (final c in typed.values) {
      c.dispose();
    }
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
      values[k] = ((values[k] ?? 0) + by).clamp(0, 9999);
      typed[k]!.text = '${values[k]!.round()}';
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
    const number = TextStyle(fontFamily: display, fontSize: 21, fontWeight: FontWeight.w700, color: ink);
    Widget row(String k) {
      final v = values[k] ?? 0, target = (targets[k] as num?) ?? 0, name = s.t('act.$k');
      final met = target > 0 && v >= target;
      return SizedBox(
        height: 46,
        child: Stack(children: [
          Positioned.fill(top: null, child: LinearProgressIndicator(value: target > 0 ? (v / target).clamp(0.0, 1.0).toDouble() : 0, minHeight: 1.5, color: color, backgroundColor: line)),
          Row(children: [
            Expanded(child: Text(name, maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 15.5))),
            if (v > 0) IconButton(key: Key('minus_$k'), tooltip: '-1 $name', color: quiet, iconSize: 20, icon: const Icon(Icons.remove), onPressed: () => change(s, k, -1)),
            SizedBox(width: 46, child: TextField(
              key: Key('num_$k'), controller: typed[k], keyboardType: TextInputType.number, textAlign: TextAlign.right,
              inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(4)],
              style: number.copyWith(color: met ? color : ink), decoration: bare(number),
              onTap: () => typed[k]!.selection = TextSelection(baseOffset: 0, extentOffset: typed[k]!.text.length),
              onChanged: (t) { setState(() => values[k] = num.tryParse(t) ?? 0); keep(s); },
            )),
            SizedBox(width: 48, child: Padding(padding: const EdgeInsets.only(left: 6, top: 4), child: Text(target > 0 ? s.t('report.of', {'n': target}) : '', maxLines: 1, style: const TextStyle(fontSize: 13, color: quiet)))),
            IconButton.filled(
              key: Key('plus_$k'), tooltip: '+1 $name', iconSize: 21, icon: const Icon(Icons.add),
              style: IconButton.styleFrom(backgroundColor: const Color(0xFFF1F1EE), foregroundColor: ink, fixedSize: const Size(40, 40), minimumSize: const Size(40, 40)),
              onPressed: () => change(s, k, 1),
            ),
          ]),
        ]),
      );
    }

    // Premium is asked only once there is a policy to go with it.
    final money = (values['policies'] ?? 0) > 0 || premium.text.isNotEmpty;
    return Card(
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(18, 8, 14, 16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          SizedBox(
            height: 44,
            child: Row(children: [
              Expanded(child: Text(s.t('report.title'), style: const TextStyle(fontFamily: display, fontSize: 19, fontWeight: FontWeight.w700))),
              if (sent) Padding(padding: const EdgeInsets.only(right: 4), child: Icon(Icons.check, size: 16, color: bandColor('green'))),
              Text(state, style: TextStyle(fontSize: 13, fontWeight: FontWeight.w500, color: sent ? bandColor('green') : quiet)),
              if (s.on('voice_reporting'))
                IconButton(
                  tooltip: s.t('more.voice'), icon: const Icon(Icons.mic_none), color: ink,
                  onPressed: () async {
                    await Navigator.of(context).push(MaterialPageRoute(builder: (_) => const VoiceScreen()));
                    await widget.onSaved();
                  },
                ),
            ]),
          ),
          for (final k in activities) row(k),
          if (money) SizedBox(
            height: 50,
            child: Row(children: [
              Expanded(child: Text(s.t('act.premium'), style: const TextStyle(fontSize: 15.5))),
              const Text('₹', style: number),
              SizedBox(width: 92, child: TextField(
                key: const Key('premium'), controller: premium, keyboardType: TextInputType.number, textAlign: TextAlign.right,
                style: number, decoration: bare(number),
                onChanged: (_) { setState(() {}); keep(s); },
              )),
              if (s.on('business_verification')) TextButton(onPressed: () async { if (await addPolicy(context)) await widget.onSaved(); }, child: Text(s.t('quick.policy'))),
            ]),
          ),
          if (!sent) Padding(
            padding: const EdgeInsets.only(top: 12, right: 4),
            child: FilledButton(
              onPressed: busy || waiting ? null : () => save(s),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)),
              child: Text(s.t('report.save')),
            ),
          ),
        ]),
      ),
    );
  }
}
