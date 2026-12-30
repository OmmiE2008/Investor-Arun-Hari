import 'package:flutter/material.dart';

import '../app_state.dart';
import '../graphics.dart';
import 'business.dart';
import 'devices.dart';
import 'engage.dart';
import 'programme.dart';
import 'practice.dart';
import 'privacy.dart';
import 'rewards.dart';
import 'webinars.dart';

/// Everything that is not in the bottom tabs, in three named groups of icons.
class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w));
    const red = Color(0xFFC8102E), blue = Color(0xFF2457C5), green = Color(0xFF1D7A3A), amber = Color(0xFFA15C00), purple = Color(0xFF6A3FC9), teal = Color(0xFF0F7A70), gray = Color(0xFF555555);
    IconLink link(IconData icon, String key, Color color, Widget w) => IconLink(icon: icon, label: s.t(key), color: color, onTap: () => open(w));
    final groups = <(String, List<IconLink>)>[
      ('more.g_progress', [
        if (s.on('daily_execution')) ...[
          link(Icons.check_circle_outline, 'tasks.title', green, const TasksScreen()),
          link(Icons.calendar_month_outlined, 'more.calendar', blue, const CalendarScreen()),
          link(Icons.insights_outlined, 'disc.title', red, const DisciplineScreen()),
          link(Icons.list_alt, 'hist.title', gray, const HistoryScreen()),
        ],
        if (s.on('business_verification')) link(Icons.work_outline, 'plan.business', green, const BusinessScreen()),
        if (s.on('assessment')) link(Icons.explore_outlined, 'assess.title', teal, const AssessmentScreen()),
        if (s.on('points')) link(Icons.redeem_outlined, 'pts.title', amber, const RewardsScreen()),
        if (s.on('achievements')) link(Icons.emoji_events_outlined, 'ach.title', purple, const AchievementsScreen()),
        if (s.on('leave')) link(Icons.beach_access_outlined, 'more.leave', amber, const LeaveScreen()),
      ]),
      ('more.g_together', [
        if (s.on('role_play')) link(Icons.record_voice_over_outlined, 'more.practice', teal, const PracticeScreen()),
        if (s.on('academy')) link(Icons.videocam_outlined, 'more.webinars', blue, const WebinarsScreen()),
        if (s.on('competitions')) link(Icons.leaderboard_outlined, 'more.competitions', purple, const CompetitionsScreen()),
        if (s.on('community')) link(Icons.people_outline, 'more.community', red, const CommunityScreen()),
        if (s.on('groups')) link(Icons.groups_outlined, 'groups.title', green, const GroupsScreen()),
        if (s.on('content_library')) link(Icons.local_library_outlined, 'learn.library', amber, const LibraryScreen()),
      ]),
      ('more.g_account', [
        if (s.on('accountability')) link(Icons.gavel_outlined, 'more.notices', gray, const AccountabilityScreen()),
        link(Icons.settings_outlined, 'set.title', gray, const SettingsScreen()),
        link(Icons.privacy_tip_outlined, 'more.privacy', gray, const PrivacyScreen()),
        link(Icons.devices_outlined, 'more.devices', gray, const DevicesScreen()),
      ]),
    ];
    return ListView(padding: const EdgeInsets.fromLTRB(12, 0, 12, 12), children: [
      for (final (title, items) in groups)
        if (items.isNotEmpty) ...[
          Padding(padding: const EdgeInsets.fromLTRB(4, 8, 4, 4), child: Text(s.t(title), style: const TextStyle(fontWeight: FontWeight.w800))),
          Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(4), child: IconGrid(items: items))),
        ],
      ListTile(
        leading: const Icon(Icons.language),
        title: Text(s.t('more.language')),
        trailing: FutureBuilder<dynamic>(
          future: s.api.get('/v1/languages'),
          builder: (context, snap) {
            final langs = ((snap.data as List?) ?? const []).cast<Map>();
            if (langs.isEmpty) return Text(s.locale);
            return DropdownButton<String>(
              value: langs.any((l) => l['code'] == s.locale) ? s.locale : null,
              items: [for (final l in langs) DropdownMenuItem(value: l['code'] as String, child: Text(l['nativeName'] as String))],
              onChanged: (v) => v == null ? null : s.setLocale(v),
            );
          },
        ),
      ),
      ListTile(leading: const Icon(Icons.logout), title: Text(s.t('common.sign_out')), onTap: s.signOut),
    ]);
  }
}
