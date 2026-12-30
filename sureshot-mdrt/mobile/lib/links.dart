import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import 'app_state.dart';
import 'screens/business.dart';
import 'screens/devices.dart';
import 'screens/engage.dart';
import 'screens/mentor.dart';
import 'screens/privacy.dart';
import 'screens/programme.dart';
import 'screens/practice.dart';
import 'screens/rewards.dart';
import 'screens/webinars.dart';

/// Opens the place a message or an alert points to. The server uses the web app's addresses, so they are matched to phone screens here.
Future<void> openLink(BuildContext context, String link) async {
  final uri = Uri.tryParse(link);
  if (uri == null) return;
  if (uri.scheme == 'https') {
    await launchUrl(uri, mode: LaunchMode.externalApplication);
    return;
  }
  final path = uri.path;
  final screen = switch (path) {
    '/assessment' => const AssessmentScreen(),
    '/community' => const CommunityScreen(),
    '/more/tasks' => const TasksScreen(),
    '/more/discipline' => const DisciplineScreen(),
    '/more/history' => const HistoryScreen(),
    '/more/calendar' || '/calendar' => const CalendarScreen(),
    '/more/achievements' => const AchievementsScreen(),
    '/more/rewards' => const RewardsScreen(),
    '/more/competitions' => const CompetitionsScreen(),
    '/more/webinars' || '/learn/webinars' => const WebinarsScreen(),
    '/more/groups' => const GroupsScreen(),
    '/more/leave' => const LeaveScreen(),
    '/more/notices' || '/more/accountability' => const AccountabilityScreen(),
    '/more/practice' => const PracticeScreen(),
    '/more/privacy' || '/me/privacy' => const PrivacyScreen(),
    '/more/devices' => const DevicesScreen(),
    '/more/settings' => const SettingsScreen(),
    '/plan' when uri.queryParameters['tab'] == 'business' => const BusinessScreen(),
    _ when path.startsWith('/mentor/') && path.length > 8 => QueryScreen(id: path.substring(8)),
    _ when path.startsWith('/community/') => PostScreen(id: path.substring(11)),
    _ => null,
  };
  final nav = Navigator.of(context);
  if (screen != null) {
    await nav.push(MaterialPageRoute(builder: (_) => screen));
    return;
  }
  // Everything else lives in one of the five tabs.
  final tab = switch (path.split('/').elementAtOrNull(1)) { 'plan' || 'goals' => 1, 'learn' => 2, 'mentor' => 3, 'more' => 4, _ => 0 };
  AppScope.of(context).openTab(tab);
  nav.popUntil((r) => r.isFirst);
}
