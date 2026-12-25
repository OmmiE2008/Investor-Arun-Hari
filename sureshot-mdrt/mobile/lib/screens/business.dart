import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../app_state.dart';
import '../graphics.dart';
import 'programme.dart';

const _statusColor = {'Verified': Color(0xFF1D7A3A), 'Rejected': Color(0xFFC8102E), 'Pending': Color(0xFFA15C00)};

/// Opens the add-policy sheet. True when a policy was sent to be checked.
Future<bool> addPolicy(BuildContext context) async {
  final sent = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, useSafeArea: true, builder: (_) => const AddPolicySheet());
  if (sent == true && context.mounted) toast(context, AppScope.of(context).t('biz.sent'));
  return sent == true;
}

/// The policies an agent has reported, how far they are to the goal, and a button to add one.
class BusinessScreen extends StatelessWidget {
  const BusinessScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('plan.business'))),
      body: Loader<(Map, List<Map>)>(
        load: () async {
          final r = await Future.wait([s.api.get('/v1/today'), s.api.get('/v1/business')]);
          return (r[0] as Map, (r[1] as List).cast<Map>());
        },
        builder: (context, d, reload) {
          final p = d.$1['progress'] as Map?;
          final pending = (p?['pending'] as num?) ?? 0;
          return ListView(padding: const EdgeInsets.all(12), children: [
            if (p != null)
              for (final (key, percent, of) in [
                if (p['targetSet'] == true) ('stat.mdrt', p['percent'] as num, p['target'] as num),
                if (((p['goalPremium'] as num?) ?? 0) > 0) ('stat.goal', p['goalPercent'] as num, p['goalPremium'] as num),
              ])
                Card(margin: const EdgeInsets.only(bottom: 8), child: Padding(padding: const EdgeInsets.all(12), child: Row(children: [
                  RingChart(label: s.t(key), center: '${percent.round()}%', size: 72, stroke: 7, fontSize: 16, textColor: Colors.black87, track: const Color(0xFFE9E6E4), rings: [(percent: percent.toDouble(), color: bandColor(s.band))]),
                  const SizedBox(width: 14),
                  Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(s.t(key), style: const TextStyle(fontWeight: FontWeight.w800)),
                    Text(s.t('mdrt.verified_of', {'verified': rupees((p['verified'] as num?) ?? 0), 'target': rupees(of)})),
                  ])),
                ]))),
            if (pending > 0) Padding(padding: const EdgeInsets.fromLTRB(4, 0, 4, 8), child: Text(s.t('stat.pending', {'amount': rupees(pending)}))),
            FilledButton.icon(
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)),
              onPressed: () async { if (await addPolicy(context)) await reload(); },
              icon: const Icon(Icons.add), label: Text(s.t('biz.add')),
            ),
            const SizedBox(height: 8),
            if (d.$2.isEmpty) Padding(padding: const EdgeInsets.all(24), child: Text(s.t('biz.none'), textAlign: TextAlign.center)),
            for (final b in d.$2)
              Card(margin: const EdgeInsets.only(bottom: 8), child: Padding(padding: const EdgeInsets.all(12), child: Row(children: [
                Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text([if ((b['planName'] as String?)?.isNotEmpty == true) b['planName'] else b['policyNumber'], b['customerInitials']].join(', '), style: const TextStyle(fontWeight: FontWeight.w700)),
                  Text('${b['policyNumber']}, ${shortDate(b['date'] as String)}', style: Theme.of(context).textTheme.bodySmall),
                  if ((b['note'] as String?)?.isNotEmpty == true) Text(b['note'] as String, style: const TextStyle(fontSize: 13)),
                ])),
                const SizedBox(width: 8),
                Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
                  Text(rupees(b['firstYearPremium'] as num), style: const TextStyle(fontWeight: FontWeight.w800)),
                  Text(s.t('status.${b['status']}'), style: TextStyle(fontSize: 13, fontWeight: FontWeight.w700, color: _statusColor[b['status']])),
                ]),
              ]))),
          ]);
        },
      ),
    );
  }
}

/// Five short fields. The server checks them and an admin verifies the policy before it counts.
class AddPolicySheet extends StatefulWidget {
  const AddPolicySheet({super.key});
  @override
  State<AddPolicySheet> createState() => _AddPolicySheetState();
}

class _AddPolicySheetState extends State<AddPolicySheet> {
  final policy = TextEditingController(), initials = TextEditingController(), plan = TextEditingController(), premium = TextEditingController();
  DateTime date = DateTime.now();
  String? error;
  bool busy = false;

  @override
  void dispose() {
    for (final c in [policy, initials, plan, premium]) {
      c.dispose();
    }
    super.dispose();
  }

  num get amount => num.tryParse(premium.text) ?? 0;
  bool get ready => policy.text.trim().isNotEmpty && initials.text.trim().isNotEmpty && plan.text.trim().isNotEmpty && amount > 0;

  Future<void> send(AppState s) async {
    setState(() { busy = true; error = null; });
    try {
      await s.api.post('/v1/business', {'policyNumber': policy.text.trim(), 'customerInitials': initials.text.trim(), 'planName': plan.text.trim(), 'firstYearPremium': amount, 'date': isoDate(date)});
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (mounted) setState(() { busy = false; error = errorText(e, s); });
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    Widget field(String key, TextEditingController c, String label, {TextInputType? type, List<TextInputFormatter>? only, String? help, TextCapitalization caps = TextCapitalization.none}) => TextField(
          key: Key(key), controller: c, keyboardType: type, inputFormatters: only, textCapitalization: caps, onChanged: (_) => setState(() {}),
          decoration: InputDecoration(labelText: label, helperText: help, helperMaxLines: 2),
        );
    const gap = SizedBox(height: 10, width: 12);
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 16, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(s.t('biz.add'), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800)),
        gap,
        field('biz_policy', policy, s.t('biz.policy'), caps: TextCapitalization.characters),
        gap,
        field('biz_plan', plan, s.t('biz.plan'), caps: TextCapitalization.words),
        gap,
        Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(child: field('biz_premium', premium, s.t('biz.premium'), type: TextInputType.number, only: [FilteringTextInputFormatter.digitsOnly])),
          gap,
          Expanded(child: InkWell(
            onTap: () async {
              final d = await showDatePicker(context: context, initialDate: date, firstDate: DateTime(date.year - 1), lastDate: DateTime.now());
              if (d != null) setState(() => date = d);
            },
            child: InputDecorator(decoration: InputDecoration(labelText: s.t('biz.date'), suffixIcon: const Icon(Icons.calendar_month_outlined, size: 20)), child: Text(shortDate(isoDate(date)))),
          )),
        ]),
        gap,
        field('biz_initials', initials, s.t('biz.initials'), help: s.t('biz.initials_hint'), only: [LengthLimitingTextInputFormatter(6)], caps: TextCapitalization.characters),
        if (error != null) Padding(padding: const EdgeInsets.only(top: 10), child: Text(error!, style: TextStyle(color: Theme.of(context).colorScheme.error))),
        const SizedBox(height: 14),
        FilledButton(key: const Key('biz_send'), style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)), onPressed: ready && !busy ? () => send(s) : null, child: Text(s.t('biz.send'))),
      ])),
    );
  }
}
