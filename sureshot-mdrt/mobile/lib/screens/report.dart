import 'package:flutter/material.dart';

import '../app_state.dart';
import 'voice.dart';

const activities = ['calls', 'prospects', 'meetings', 'presentations', 'policies'];

/// Today's report: tap counters for each activity, premium, then save. Voice entry when the module is on.
class ReportScreen extends StatelessWidget {
  const ReportScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<Map<String, dynamic>>(
      load: () async => Map<String, dynamic>.from(await s.api.get('/v1/today') as Map),
      builder: (context, d, reload) => d['reportState'] == 'off'
          ? ListView(children: [Padding(padding: const EdgeInsets.all(24), child: Text(s.t('report.off')))])
          : ReportForm(today: d, onSaved: reload),
    );
  }
}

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

  @override
  void initState() {
    super.initState();
    values = {for (final e in ((widget.today['today_Values'] as Map?) ?? const {}).entries) e.key as String: e.value as num};
    if ((values['premium'] ?? 0) > 0) premium.text = values['premium']!.round().toString();
  }

  @override
  void dispose() {
    premium.dispose();
    super.dispose();
  }

  Future<void> save(AppState s) async {
    setState(() => busy = true);
    try {
      final v = {...values, 'premium': num.tryParse(premium.text.replaceAll(',', '')) ?? 0};
      await s.api.put('/v1/daily/report', {'date': widget.today['today'], 'values': v});
      if (mounted) toast(context, s.t('report.saved', {'time': TimeOfDay.now().format(context)}));
      await widget.onSaved();
    } catch (e) {
      if (mounted) toast(context, errorText(e, s));
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final targets = (widget.today['targets'] as Map?) ?? const {};
    final done = widget.today['reportState'] == 'done';
    return ListView(padding: const EdgeInsets.all(16), children: [
      Row(children: [
        Expanded(child: Text(s.t('report.tap_hint'), style: Theme.of(context).textTheme.bodySmall)),
        Chip(label: Text(done ? s.t('cal.reported') : s.t('cal.due')), backgroundColor: done ? Colors.green.shade100 : Colors.red.shade100),
      ]),
      for (final k in activities)
        Card(child: ListTile(
          title: Text(s.t('act.$k')),
          subtitle: targets[k] == null ? null : Text(s.t('report.target', {'n': targets[k]})),
          trailing: Row(mainAxisSize: MainAxisSize.min, children: [
            IconButton(key: Key('minus_$k'), icon: const Icon(Icons.remove_circle_outline), onPressed: (values[k] ?? 0) <= 0 ? null : () => setState(() => values[k] = (values[k] ?? 0) - 1)),
            SizedBox(width: 36, child: Text('${values[k] ?? 0}', textAlign: TextAlign.center, style: TextStyle(fontSize: 20, fontWeight: FontWeight.bold,
                color: targets[k] != null && (values[k] ?? 0) >= (targets[k] as num) ? Colors.green.shade700 : null))),
            IconButton(key: Key('plus_$k'), icon: const Icon(Icons.add_circle), onPressed: () => setState(() => values[k] = (values[k] ?? 0) + 1)),
          ]),
        )),
      const SizedBox(height: 8),
      TextField(controller: premium, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: s.t('act.premium'), prefixText: '₹ ', border: const OutlineInputBorder())),
      const SizedBox(height: 16),
      FilledButton.icon(onPressed: busy ? null : () => save(s), icon: const Icon(Icons.check), label: Text(s.t('report.save')),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52), backgroundColor: bandColor(s.band))),
      if (s.on('voice_reporting')) ...[
        const SizedBox(height: 8),
        OutlinedButton.icon(
          onPressed: () async {
            await Navigator.of(context).push(MaterialPageRoute(builder: (_) => const VoiceScreen()));
            await widget.onSaved();
          },
          icon: const Icon(Icons.mic),
          label: Text(s.t('more.voice')),
        ),
      ],
    ]);
  }
}
