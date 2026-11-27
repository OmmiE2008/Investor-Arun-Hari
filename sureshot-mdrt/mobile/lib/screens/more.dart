import 'package:flutter/material.dart';

import '../app_state.dart';
import 'devices.dart';
import 'engage.dart';
import 'programme.dart';
import 'notifications.dart';
import 'practice.dart';
import 'privacy.dart';
import 'voice.dart';
import 'webinars.dart';

/// Everything else: assessment, goals, daily tasks, discipline, history, calendar, leave, community, groups, competitions,
/// achievements, library, notices and accountability, settings, practice, voice report, webinars, notifications, privacy, language and sign out.
class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w));
    return ListView(children: [
      ListTile(leading: const Icon(Icons.notifications_outlined), title: Text(s.t('more.notifications')), onTap: () => open(const NotificationsScreen())),
      if (s.on('assessment')) ListTile(leading: const Icon(Icons.explore_outlined), title: Text(s.t('assess.title')), onTap: () => open(const AssessmentScreen())),
      if (s.on('goals')) ListTile(leading: const Icon(Icons.flag_outlined), title: Text(s.t('goals.title')), onTap: () => open(const GoalsScreen())),
      if (s.on('daily_execution')) ...[
        ListTile(leading: const Icon(Icons.checklist), title: Text(s.t('tasks.title')), onTap: () => open(const TasksScreen())),
        ListTile(leading: const Icon(Icons.insights_outlined), title: Text(s.t('disc.title')), onTap: () => open(const DisciplineScreen())),
        ListTile(leading: const Icon(Icons.history), title: Text(s.t('hist.title')), onTap: () => open(const HistoryScreen())),
        ListTile(leading: const Icon(Icons.calendar_month_outlined), title: Text(s.t('more.calendar')), onTap: () => open(const CalendarScreen())),
      ],
      if (s.on('leave')) ListTile(leading: const Icon(Icons.beach_access_outlined), title: Text(s.t('more.leave')), onTap: () => open(const LeaveScreen())),
      if (s.on('community')) ListTile(leading: const Icon(Icons.people_outline), title: Text(s.t('more.community')), onTap: () => open(const CommunityScreen())),
      if (s.on('groups')) ListTile(leading: const Icon(Icons.groups_outlined), title: Text(s.t('groups.title')), onTap: () => open(const GroupsScreen())),
      if (s.on('competitions')) ListTile(leading: const Icon(Icons.leaderboard_outlined), title: Text(s.t('more.competitions')), onTap: () => open(const CompetitionsScreen())),
      if (s.on('achievements')) ListTile(leading: const Icon(Icons.emoji_events_outlined), title: Text(s.t('ach.title')), onTap: () => open(const AchievementsScreen())),
      if (s.on('content_library')) ListTile(leading: const Icon(Icons.local_library_outlined), title: Text(s.t('learn.library')), onTap: () => open(const LibraryScreen())),
      if (s.on('accountability')) ListTile(leading: const Icon(Icons.gavel_outlined), title: Text(s.t('acc.title')), onTap: () => open(const AccountabilityScreen())),
      ListTile(leading: const Icon(Icons.settings_outlined), title: Text(s.t('set.title')), onTap: () => open(const SettingsScreen())),
      if (s.on('role_play')) ListTile(leading: const Icon(Icons.record_voice_over_outlined), title: Text(s.t('more.practice')), onTap: () => open(const PracticeScreen())),
      if (s.on('voice_reporting')) ListTile(leading: const Icon(Icons.mic_none), title: Text(s.t('more.voice')), onTap: () => open(const VoiceScreen())),
      if (s.on('academy')) ListTile(leading: const Icon(Icons.video_call_outlined), title: Text(s.t('more.webinars')), onTap: () => open(const WebinarsScreen())),
      ListTile(leading: const Icon(Icons.devices_outlined), title: Text(s.t('more.devices')), onTap: () => open(const DevicesScreen())),
      ListTile(leading: const Icon(Icons.privacy_tip_outlined), title: Text(s.t('more.privacy')), onTap: () => open(const PrivacyScreen())),
      const Divider(),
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
