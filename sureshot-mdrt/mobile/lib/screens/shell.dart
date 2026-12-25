import 'package:flutter/material.dart';

import '../app_state.dart';
import '../graphics.dart';
import 'home.dart';
import 'learn.dart';
import 'mentor.dart';
import 'more.dart';
import 'notifications.dart';
import 'programme.dart';

/// Bottom navigation: Home (with today's report), My plan, Learn, Mentor, More.
class Shell extends StatefulWidget {
  const Shell({super.key});
  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  int index = 0;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final name = ((s.me?['fullName'] as String?) ?? '').split(' ').first;
    final cohort = s.me?['cohort'] as Map?;
    final day = cohort?['programmeDay'];
    final pages = <(String, IconData, Widget)>[
      (s.t('tab.home'), Icons.home_outlined, HomeScreen(onTab: (i) => setState(() => index = i))),
      (s.t('tab.plan'), Icons.track_changes, s.on('goals') ? const GoalsScreen(embedded: true) : Center(child: Text(s.t('common.off_module')))),
      (s.t('tab.learn'), Icons.school_outlined, const LearnScreen()),
      (s.t('tab.mentor'), Icons.forum_outlined, const MentorScreen()),
      (s.t('tab.more'), Icons.grid_view_outlined, const MoreScreen()),
    ];
    return Scaffold(
      backgroundColor: bandTint(s.band),
      appBar: AppBar(
        backgroundColor: bandTint(s.band),
        scrolledUnderElevation: 0,
        toolbarHeight: 52,
        centerTitle: false,
        title: index == 0
            ? Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(s.t('home.hello', {'name': name}), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800, height: 1.2)),
                if (day != null) Text(s.t('home.day_of', {'day': day, 'total': 365}), style: TextStyle(fontSize: 13, color: Colors.grey.shade700, height: 1.2)),
              ])
            : Text(pages[index].$1, style: const TextStyle(fontWeight: FontWeight.w800)),
        actions: [
          if (s.on('notifications'))
            IconButton(tooltip: s.t('more.notifications'), icon: const Icon(Icons.notifications_none), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const NotificationsScreen()))),
        ],
      ),
      body: SafeArea(child: pages[index].$3),
      bottomNavigationBar: NavigationBar(
        height: 64,
        selectedIndex: index,
        onDestinationSelected: (i) => setState(() => index = i),
        destinations: [for (final p in pages) NavigationDestination(icon: Icon(p.$2), label: p.$1)],
      ),
    );
  }
}
