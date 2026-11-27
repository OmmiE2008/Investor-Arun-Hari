import 'package:flutter/material.dart';

import '../app_state.dart';

/// Today: programme day, performance band, the one thing to do next, discipline and MDRT progress.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key, required this.onReport});
  final VoidCallback onReport;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<Map<String, dynamic>>(
      load: () async => Map<String, dynamic>.from(await s.api.get('/v1/today') as Map),
      builder: (context, d, reload) {
        final perf = d['performance'] as Map?;
        WidgetsBinding.instance.addPostFrameCallback((_) => s.setBand(perf?['band'] as String?));
        final disc = d['discipline'] as Map?;
        final prog = d['progress'] as Map?;
        final name = ((s.me?['fullName'] as String?) ?? '').split(' ').first;
        return ListView(padding: const EdgeInsets.all(16), children: [
          Container(
            padding: const EdgeInsets.all(18),
            decoration: BoxDecoration(color: bandColor(s.band), borderRadius: BorderRadius.circular(16)),
            child: DefaultTextStyle(
              style: const TextStyle(color: Colors.white),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(s.t('home.hello', {'name': name}), style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800, color: Colors.white)),
                if (d['programmeDay'] != null) Text(s.t('home.day_of', {'day': d['programmeDay'], 'total': d['totalDays']})),
                if (perf != null) ...[
                  const SizedBox(height: 8),
                  Text('${s.t('perf.score')}: ${perf['score']}', style: const TextStyle(fontSize: 18, fontWeight: FontWeight.bold, color: Colors.white)),
                  Text(s.t('perf.${perf['band']}')),
                ],
                if (disc != null) Text(s.t('perf.streak_days', {'n': disc['streak']})),
              ]),
            ),
          ),
          const SizedBox(height: 12),
          if (d['reportState'] == 'due')
            Card(child: ListTile(
              leading: const Icon(Icons.edit_note),
              title: Text(s.t('next.report')),
              subtitle: Text(s.t('next.report_sub')),
              trailing: const Icon(Icons.chevron_right),
              onTap: onReport,
            )),
          if (d['reportState'] == 'done') Card(child: ListTile(leading: const Icon(Icons.check_circle, color: Colors.green), title: Text(s.t('home.all_done')))),
          if (disc != null) Card(child: ListTile(title: Text(s.t('stat.discipline')), trailing: Text('${disc['score'] ?? '–'}', style: const TextStyle(fontSize: 20, fontWeight: FontWeight.bold)))),
          if (prog != null && prog['targetSet'] == true)
            Card(child: Padding(padding: const EdgeInsets.all(14), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(s.t('stat.mdrt'), style: const TextStyle(fontWeight: FontWeight.bold)),
              const SizedBox(height: 8),
              LinearProgressIndicator(value: ((prog['percent'] as num?) ?? 0) / 100, minHeight: 8),
              const SizedBox(height: 6),
              Text('${s.t('stat.verified')}: ₹${(prog['verified'] as num).round()}  ·  ${s.t('stat.pending')}: ₹${(prog['pending'] as num).round()}'),
            ]))),
          for (final e in (d['events'] as List? ?? const []))
            Card(child: ListTile(leading: const Icon(Icons.event), title: Text((e as Map)['title'] as String), subtitle: Text('${e['date']} ${e['startTime'] ?? ''}'))),
        ]);
      },
    );
  }
}
