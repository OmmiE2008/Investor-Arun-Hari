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

/// Everything that is not in the bottom tabs, in two named groups of icons. Account things sit behind the gear.
class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w));
    IconLink link(IconData icon, String key, Widget w) => IconLink(icon: icon, label: s.t(key), onTap: () => open(w));
    final groups = <(String, List<IconLink>)>[
      ('more.g_progress', [
        if (s.on('daily_execution')) ...[
          link(Icons.check_circle_outline, 'tasks.title', const TasksScreen()),
          link(Icons.calendar_month_outlined, 'more.calendar', const CalendarScreen()),
          link(Icons.insights_outlined, 'disc.title', const DisciplineScreen()),
          link(Icons.list_alt, 'hist.title', const HistoryScreen()),
        ],
        if (s.on('business_verification')) link(Icons.work_outline, 'plan.business', const BusinessScreen()),
        if (s.on('assessment')) link(Icons.explore_outlined, 'assess.title', const AssessmentScreen()),
        if (s.on('points')) link(Icons.redeem_outlined, 'pts.title', const RewardsScreen()),
        if (s.on('achievements')) link(Icons.emoji_events_outlined, 'ach.title', const AchievementsScreen()),
        if (s.on('leave')) link(Icons.beach_access_outlined, 'more.leave', const LeaveScreen()),
      ]),
      ('more.g_together', [
        if (s.on('role_play')) link(Icons.record_voice_over_outlined, 'more.practice', const PracticeScreen()),
        if (s.on('academy')) link(Icons.videocam_outlined, 'more.webinars', const WebinarsScreen()),
        if (s.on('competitions')) link(Icons.leaderboard_outlined, 'more.competitions', const CompetitionsScreen()),
        if (s.on('community')) link(Icons.people_outline, 'more.community', const CommunityScreen()),
        if (s.on('groups')) link(Icons.groups_outlined, 'groups.title', const GroupsScreen()),
        if (s.on('content_library')) link(Icons.local_library_outlined, 'learn.library', const LibraryScreen()),
      ]),
    ];
    final name = (s.me?['fullName'] as String?) ?? '';
    return ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 20), children: [
      Card(margin: EdgeInsets.zero, child: ListTile(
        minTileHeight: 72,
        leading: CircleAvatar(radius: 22, backgroundColor: bandAction(s.band), child: Text(name.split(' ').where((w) => w.isNotEmpty).take(2).map((w) => w[0]).join(), style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w600))),
        title: Text(name, style: const TextStyle(fontWeight: FontWeight.w600)),
        subtitle: ((s.me?['cohort'] as Map?)?['name'] as String?) == null ? null : Text((s.me!['cohort'] as Map)['name'] as String),
        trailing: Icon(Icons.settings_outlined, semanticLabel: s.t('set.title')),
        onTap: () => open(const AccountScreen()),
      )),
      for (final (title, items) in groups)
        if (items.isNotEmpty) ...[
          Padding(padding: const EdgeInsets.fromLTRB(2, 20, 2, 10), child: Text(s.t(title), style: const TextStyle(fontFamily: display, fontSize: 17, fontWeight: FontWeight.w700))),
          Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(8), child: IconGrid(items: items))),
        ],
    ]);
  }
}

/// Everything about the account itself. It works without internet, so signing out always does too.
class AccountScreen extends StatelessWidget {
  const AccountScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    Widget row(String key, Widget w) => ListTile(title: Text(s.t(key)), trailing: const Icon(Icons.chevron_right, color: quiet), onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w)));
    final rows = [
      ValueListenableBuilder(valueListenable: FitToScreen.on, builder: (_, on, child) => SwitchListTile(key: const Key('fit'), value: on, title: Text(s.t('dev.fit')), onChanged: (v) { FitToScreen.on.value = v; s.prefs.write('fit', v ? 'on' : 'off'); })),
      row('set.notifications', const SettingsScreen()),
      row('more.devices', const DevicesScreen()),
      row('more.privacy', const PrivacyScreen()),
      if (s.on('accountability')) row('more.notices', const AccountabilityScreen()),
      ListTile(
        title: Text(s.t('more.language')),
        trailing: FutureBuilder<dynamic>(
          future: s.api.get('/v1/languages'),
          builder: (context, snap) {
            final langs = ((snap.data as List?) ?? const []).cast<Map>();
            if (langs.isEmpty) return Text(s.locale);
            return DropdownButton<String>(
              value: langs.any((l) => l['code'] == s.locale) ? s.locale : null,
              underline: const SizedBox(),
              items: [for (final l in langs) DropdownMenuItem(value: l['code'] as String, child: Text(l['nativeName'] as String))],
              onChanged: (v) => v == null ? null : s.setLocale(v),
            );
          },
        ),
      ),
    ];
    return Scaffold(
      appBar: AppBar(title: Text(s.t('set.title'))),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Card(margin: EdgeInsets.zero, child: Column(children: [for (final (i, r) in rows.indexed) ...[if (i > 0) const Divider(height: 1, indent: 16, endIndent: 16), r]])),
        const SizedBox(height: 16),
        OutlinedButton(style: OutlinedButton.styleFrom(backgroundColor: Colors.white, minimumSize: const Size.fromHeight(50)), onPressed: () { Navigator.of(context).popUntil((r) => r.isFirst); s.signOut(); }, child: Text(s.t('common.sign_out'))),
      ]),
    );
  }
}
