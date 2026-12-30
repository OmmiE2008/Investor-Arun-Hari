import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import 'programme.dart';
import 'report.dart';
import 'rewards.dart';

/// Today on one screen: how am I doing, today's report, and what is on next.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key, required this.onTab});

  /// Opens another bottom tab (1 plan, 2 learn).
  final ValueChanged<int> onTab;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<Map<String, dynamic>>(
      load: () async => Map<String, dynamic>.from(await s.api.get('/v1/today') as Map),
      builder: (context, d, reload) {
        final perf = d['performance'] as Map?;
        WidgetsBinding.instance.addPostFrameCallback((_) => s.setBand(perf?['band'] as String?));
        final started = d['programmeDay'] != null;
        final primary = (d['primary'] as Map?)?['key'] as String?;
        final events = ((d['events'] as List?) ?? const []).cast<Map>();
        final next = events.where((e) => e['attended'] != true).firstOrNull ?? events.firstOrNull;
        void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w)).then((_) => reload());
        final deep = bandDeep(s.band);
        return ListView(padding: const EdgeInsets.only(bottom: 16), children: [
          if (started) ScoreCard(today: d) else Container(color: deep, padding: const EdgeInsets.fromLTRB(28, 32, 28, 24), child: Text(d['day1'] == null ? s.t('home.not_scheduled') : s.t('home.starts_in', {'date': shortDate(d['day1'] as String)}), textAlign: TextAlign.center, style: const TextStyle(color: ink, fontSize: 17))),
          // The white sheet sits half on the coloured ground.
          Stack(children: [
            Positioned(top: 0, left: 0, right: 0, height: 44, child: ColoredBox(color: deep)),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                if (primary == 'assessment' || primary == 'goals') Card(
                  margin: const EdgeInsets.only(bottom: 12),
                  child: ListTile(minTileHeight: 64, title: Text(s.t('next.$primary'), style: const TextStyle(fontWeight: FontWeight.w600)), trailing: const Icon(Icons.chevron_right), onTap: () => primary == 'goals' ? onTab(1) : open(const AssessmentScreen())),
                ),
                if (started && s.on('daily_execution')) ...[
                  ReportForm(today: d, onSaved: reload),
                  const SizedBox(height: 12),
                  Card(margin: EdgeInsets.zero, child: Column(children: [
                    if (next != null) ...[_NextEvent(event: next, today: d['today'] as String?, reload: reload), const Divider(height: 1, indent: 18, endIndent: 18)],
                    ListTile(contentPadding: const EdgeInsets.symmetric(horizontal: 18), title: Text(s.t('tasks.title')), trailing: const Icon(Icons.chevron_right, color: quiet), onTap: () => open(const TasksScreen())),
                  ])),
                ],
              ]),
            ),
          ]),
        ]);
      },
    );
  }
}

/// The score, one sentence on what comes next, and the streak and points in small type.
class ScoreCard extends StatelessWidget {
  const ScoreCard({super.key, required this.today});
  final Map<String, dynamic> today;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final perf = today['performance'] as Map?;
    final streak = ((today['discipline'] as Map?)?['streak'] as num?) ?? 0;
    final parts = ((perf?['parts'] as List?) ?? const []).cast<Map>();
    final band = (perf?['band'] as String?) ?? s.band;
    final focus = perf?['focus'] as String?;
    final focusBand = parts.where((p) => p['key'] == focus).firstOrNull?['band'];
    final toNext = (perf?['toNextBand'] as num?)?.toInt() ?? 0;
    final score = (perf?['score'] as num?)?.toInt();
    final text = perf == null ? ''
        : toNext > 0 ? s.t(band == 'red' ? 'perf.to_orange' : 'perf.to_green', {'n': toNext})
        : focus != null && focusBand != 'green' ? s.t('perf.lift_part', {'part': s.t('perf.part.$focus')})
        : s.t('perf.keep_green');
    final points = (s.points?['balance'] as num?) ?? 0;
    void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w));
    Widget small(IconData icon, String label, Widget to) => TextButton.icon(
          onPressed: () => open(to), icon: Icon(icon, size: 17), label: Text(label),
          style: TextButton.styleFrom(foregroundColor: quiet, minimumSize: const Size(0, 40), padding: const EdgeInsets.symmetric(horizontal: 11), textStyle: const TextStyle(fontFamily: 'RedHatText', fontSize: 14, fontWeight: FontWeight.w500)),
        );
    return DecoratedBox(
      decoration: BoxDecoration(gradient: RadialGradient(center: const Alignment(0, -0.2), radius: 0.62, colors: [bandGlow(band), bandDeep(band)])),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 8),
        child: Column(children: [
          InkWell(
            onTap: () => open(const DisciplineScreen()),
            child: Column(children: [
              ScoreDial(label: s.t('perf.score'), score: score, next: toNext > 0 && score != null ? score + toNext : null, word: s.t('perf.$band'), lit: ringColor(band), size: MediaQuery.sizeOf(context).height < 800 ? 148 : 180),
              if (text.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 6), child: Row(mainAxisSize: MainAxisSize.min, children: [
                Flexible(child: Text(text, textAlign: TextAlign.center, style: const TextStyle(color: ink, fontSize: 16, fontWeight: FontWeight.w600, height: 1.3))),
                const Icon(Icons.chevron_right, size: 20, color: ink),
              ])),
            ]),
          ),
          if (streak > 0 || points > 0) Wrap(alignment: WrapAlignment.center, children: [
            if (streak > 0) small(Icons.local_fire_department_outlined, s.t('perf.streak_days', {'n': streak}), const DisciplineScreen()),
            if (points > 0) small(Icons.emoji_events_outlined, s.t('pts.short', {'n': points}), const RewardsScreen()),
          ]),
        ]),
      ),
    );
  }
}

class _NextEvent extends StatelessWidget {
  const _NextEvent({required this.event, required this.today, required this.reload});
  final Map event;
  final String? today;
  final Future<void> Function() reload;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final date = event['date'] as String;
    final time = (event['startTime'] as String?)?.split(':');
    final at = time == null ? '' : ', ${TimeOfDay(hour: int.parse(time[0]), minute: int.parse(time[1])).format(context)}';
    return ListTile(
        contentPadding: const EdgeInsets.symmetric(horizontal: 18),
        title: Text(event['title'] as String, maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontWeight: FontWeight.w600)),
        subtitle: Text('${date == today ? s.t('tasks.today') : shortDate(date)}$at'),
        trailing: event['kind'] == 'Holiday' || event['attended'] == true ? null : FilledButton(
          onPressed: () async {
            try {
              final r = await s.api.post('/v1/daily/events/${event['id']}/attend') as Map?;
              final url = r?['joinUrl'] as String?;
              if (url != null) await launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication);
              await reload();
            } catch (e) {
              if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
            }
          },
          child: Text(event['joinUrl'] == null ? s.t('event.done') : s.t('event.join')),
        ),
    );
  }
}
