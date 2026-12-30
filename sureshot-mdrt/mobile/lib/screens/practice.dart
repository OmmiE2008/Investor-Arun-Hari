import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';

const practiceSkills = ['opening', 'discovery', 'listening', 'needs_analysis', 'explanation', 'objection_handling', 'ethics', 'closing'];

/// AI sales role-play: pick a customer, talk it through, finish for scored feedback.
class PracticeScreen extends StatefulWidget {
  const PracticeScreen({super.key});
  @override
  State<PracticeScreen> createState() => _PracticeScreenState();
}

class _PracticeScreenState extends State<PracticeScreen> {
  Map<String, dynamic>? session;
  final text = TextEditingController(), scenario = TextEditingController();
  bool busy = false;

  @override
  void dispose() {
    text.dispose();
    scenario.dispose();
    super.dispose();
  }

  Future<void> run(AppState s, Future<dynamic> Function() fn) async {
    setState(() => busy = true);
    try {
      final r = await fn();
      setState(() => session = Map<String, dynamic>.from(r as Map));
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(appBar: AppBar(title: Text(s.t('more.practice'))), body: SafeArea(child: switch (session?['status']) {
      'Active' => active(context, s),
      'Completed' => result(context, s),
      _ => pick(context, s),
    }));
  }

  Widget pick(BuildContext context, AppState s) => Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/practice/personas?locale=${s.locale}') as List,
        builder: (context, personas, _) => ListView(padding: const EdgeInsets.all(16), children: [
          Text(s.t('practice.intro')),
          TextField(controller: scenario, maxLength: 200, decoration: InputDecoration(labelText: s.t('practice.scenario'))),
          Text(s.t('practice.pick'), style: const TextStyle(fontWeight: FontWeight.bold)),
          for (final p in personas.cast<Map>())
            Card(child: ListTile(
              enabled: !busy,
              title: Text(p['name'] as String),
              subtitle: Text('${p['summary']}\n“${p['opening']}”'),
              isThreeLine: true,
              onTap: () => run(s, () => s.api.post('/v1/practice/sessions',
                  {'persona': p['code'], 'locale': s.locale, 'scenario': scenario.text.trim().isEmpty ? null : scenario.text.trim()})),
            )),
        ]),
      );

  Widget active(BuildContext context, AppState s) {
    final turns = (session!['turns'] as List).cast<Map>();
    final id = session!['id'];
    return Column(children: [
      ListTile(title: Text(session!['personaName'] as String), trailing: Text(s.t('practice.turns_left', {'n': session!['turnsLeft']}))),
      Expanded(child: ListView(padding: const EdgeInsets.symmetric(horizontal: 16), children: [
        for (final m in turns)
          Align(
            alignment: m['speaker'] == 'agent' ? AlignmentDirectional.centerEnd : AlignmentDirectional.centerStart,
            child: Container(
              margin: const EdgeInsets.symmetric(vertical: 4),
              padding: const EdgeInsets.all(10),
              constraints: const BoxConstraints(maxWidth: 320),
              decoration: BoxDecoration(color: m['speaker'] == 'agent' ? const Color(0xFFECECE8) : Colors.grey.shade200, borderRadius: BorderRadius.circular(12)),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(m['speaker'] == 'agent' ? s.t('practice.you') : s.t('practice.customer'), style: Theme.of(context).textTheme.bodySmall),
                Text(m['text'] as String),
                for (final f in ((m['flags'] as List?) ?? const [])) Text('⚠ $f', style: const TextStyle(color: Color(0xFF9C4552), fontSize: 12)),
              ]),
            ),
          ),
      ])),
      if (busy) const LinearProgressIndicator(),
      Padding(padding: const EdgeInsets.all(8), child: Row(children: [
        Expanded(child: TextField(controller: text, minLines: 1, maxLines: 3, decoration: InputDecoration(hintText: s.t('practice.say')))),
        IconButton(icon: const Icon(Icons.send), onPressed: busy || session!['turnsLeft'] == 0 ? null : () {
          final t = text.text.trim();
          if (t.isEmpty) return;
          text.clear();
          run(s, () => s.api.post('/v1/practice/sessions/$id/say', {'text': t}));
        }),
        TextButton(onPressed: busy ? null : () => run(s, () => s.api.post('/v1/practice/sessions/$id/finish')), child: Text(s.t('practice.finish'))),
      ])),
    ]);
  }

  Widget result(BuildContext context, AppState s) {
    final scores = (session!['scores'] as Map?) ?? const {};
    List<String> list(String k) => ((session![k] as List?) ?? const []).cast<String>();
    return ListView(padding: const EdgeInsets.all(16), children: [
      Text('${session!['personaName']} · ${s.t('practice.overall')}: ${session!['overall']}/100', style: Theme.of(context).textTheme.titleMedium),
      for (final k in practiceSkills)
        Padding(padding: const EdgeInsets.symmetric(vertical: 4), child: Row(children: [
          SizedBox(width: 140, child: Text(s.t('skill.$k'))),
          Expanded(child: LinearProgressIndicator(value: ((scores[k] as num?) ?? 0) / 10, minHeight: 8,
              color: ((scores[k] as num?) ?? 0) >= 7 ? const Color(0xFF5B9E82) : ((scores[k] as num?) ?? 0) >= 4 ? const Color(0xFFC9964B) : const Color(0xFF9C4552))),
          SizedBox(width: 28, child: Text('${scores[k] ?? 0}', textAlign: TextAlign.end)),
        ])),
      for (final (key, title) in [('ethicsFlags', 'practice.ethics'), ('strengths', 'practice.strengths'), ('improvements', 'practice.improve')])
        if (list(key).isNotEmpty) ...[
          const SizedBox(height: 12),
          Text(s.t(title), style: const TextStyle(fontWeight: FontWeight.bold)),
          for (final x in list(key)) Text('• $x'),
        ],
      const SizedBox(height: 16),
      FilledButton(onPressed: () => setState(() => session = null), child: Text(s.t('practice.again'))),
    ]);
  }
}
