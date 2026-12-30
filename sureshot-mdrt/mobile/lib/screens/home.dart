import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import 'business.dart';
import 'mentor.dart';
import 'programme.dart';
import 'report.dart';

const _partIcons = {'discipline': Icons.shield_outlined, 'tasks': Icons.phone_outlined, 'meetings': Icons.handshake_outlined, 'attendance': Icons.videocam_outlined, 'goal': Icons.emoji_events_outlined};
String _level(num streak) => streak >= 60 ? 'platinum' : streak >= 21 ? 'gold' : streak >= 7 ? 'silver' : 'bronze';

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
        return ListView(padding: const EdgeInsets.fromLTRB(12, 4, 12, 8), children: [
          if (started) ScoreCard(today: d) else Card(child: ListTile(leading: const Icon(Icons.event), title: Text(d['day1'] == null ? s.t('home.not_scheduled') : s.t('home.starts_in', {'date': shortDate(d['day1'] as String)})))),
          if (primary == 'assessment' || primary == 'goals') ...[
            const SizedBox(height: 8),
            FilledButton(
              onPressed: () => primary == 'goals' ? onTab(1) : open(const AssessmentScreen()),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52), shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14))),
              child: Row(children: [Expanded(child: Text(s.t('next.$primary'))), const Icon(Icons.chevron_right)]),
            ),
          ],
          if (started && s.on('daily_execution')) ...[const SizedBox(height: 8), ReportForm(today: d, onSaved: reload)],
          const SizedBox(height: 8),
          IconGrid(items: [
            if (s.on('business_verification')) IconLink(icon: Icons.note_add_outlined, label: s.t('quick.policy'), color: const Color(0xFF1D7A3A), onTap: () async { if (await addPolicy(context)) await reload(); }),
            if (s.on('daily_execution')) IconLink(icon: Icons.check_circle_outline, label: s.t('quick.tasks'), color: const Color(0xFF2457C5), onTap: () => open(const TasksScreen())),
            if (s.on('ai_coach')) IconLink(icon: Icons.auto_awesome_outlined, label: s.t('quick.coach'), color: const Color(0xFF6A3FC9), onTap: () => onTab(2)),
            if (s.on('mentorship')) IconLink(icon: Icons.forum_outlined, label: s.t('quick.mentor'), color: const Color(0xFF0F7A70), onTap: () async {
              final sent = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => const AskSheet());
              if (sent == true && context.mounted) toast(context, s.t('common.saved'));
            }),
          ]),
          if (next != null) ...[const SizedBox(height: 4), _NextEvent(event: next, today: d['today'] as String?, reload: reload)],
        ]);
      },
    );
  }
}

/// The target graphic with a named line for every ring, then one sentence saying what moves the score.
class ScoreCard extends StatelessWidget {
  const ScoreCard({super.key, required this.today});
  final Map<String, dynamic> today;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final perf = today['performance'] as Map?;
    final streak = ((today['discipline'] as Map?)?['streak'] as num?) ?? 0;
    final parts = ((perf?['parts'] as List?) ?? const []).cast<Map>();
    final band = (perf?['band'] as String?) ?? 'green';
    final focus = perf?['focus'] as String?;
    final focusBand = parts.where((p) => p['key'] == focus).firstOrNull?['band'];
    final toNext = (perf?['toNextBand'] as num?) ?? 0;
    final (String, String) line = perf == null ? ('', '')
        : focus != null && toNext > 0 ? (s.t(band == 'red' ? 'perf.to_orange' : 'perf.to_green', {'n': toNext}), s.t('perf.tip.$focus'))
        : focus != null && focusBand != 'green' ? (s.t('perf.lift_part', {'part': s.t('perf.part.$focus')}), s.t('perf.tip.$focus'))
        : (s.t('perf.keep_green'), '');
    return Material(
      color: bandDeep(band),
      borderRadius: BorderRadius.circular(18),
      child: InkWell(
        borderRadius: BorderRadius.circular(18),
        onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const DisciplineScreen())),
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: DefaultTextStyle.merge(
            style: const TextStyle(color: Colors.white, fontSize: 13.5, height: 1.35),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Row(children: [
                RingChart(
                  label: s.t('perf.score'),
                  center: '${perf?['score'] ?? '–'}',
                  track: Colors.white.withValues(alpha: 0.16),
                  rings: [for (final p in parts) (percent: (p['percent'] as num).toDouble(), color: ringColor(p['band'] as String))],
                ),
                const SizedBox(width: 14),
                Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  Text(s.t('perf.$band'), style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
                  Row(children: [const Icon(Icons.local_fire_department_outlined, size: 16, color: Colors.white), const SizedBox(width: 4), Expanded(child: Text('${s.t('perf.streak_days', {'n': streak})}, ${s.t('level.${(s.points?['level'] as Map?)?['code'] ?? _level(streak)}')}'))]),
                  for (final p in parts)
                    Row(children: [
                      Icon(_partIcons[p['key']] ?? Icons.insights, size: 16, color: ringColor(p['band'] as String)),
                      const SizedBox(width: 8),
                      Expanded(child: Text(s.t('perf.part.${p['key']}'))),
                      Text('${p['percent']}%', style: TextStyle(fontWeight: FontWeight.w800, color: ringColor(p['band'] as String))),
                    ]),
                ])),
              ]),
              if (line.$1.isNotEmpty) ...[
                Divider(color: Colors.white.withValues(alpha: 0.2), height: 16),
                Text.rich(TextSpan(children: [TextSpan(text: line.$1, style: const TextStyle(fontWeight: FontWeight.w800)), if (line.$2.isNotEmpty) TextSpan(text: ' ${line.$2}')])),
              ],
            ]),
          ),
        ),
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
    return Card(
      margin: EdgeInsets.zero,
      child: ListTile(
        contentPadding: const EdgeInsets.symmetric(horizontal: 12), minVerticalPadding: 4, visualDensity: VisualDensity.compact,
        leading: Icon(event['kind'] == 'Webinar' ? Icons.videocam_outlined : Icons.event, color: const Color(0xFF2457C5)),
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
      ),
    );
  }
}
