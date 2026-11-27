import 'package:flutter/material.dart';

import '../app_state.dart';
import 'home.dart';
import 'learn.dart';
import 'mentor.dart';
import 'more.dart';
import 'report.dart';

/// Bottom navigation: Home, Report, Learn, Mentor, More.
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
    final pages = <(String, IconData, Widget)>[
      (s.t('tab.home'), Icons.home_outlined, HomeScreen(onReport: () => setState(() => index = 1))),
      (s.t('report.title'), Icons.edit_note, const ReportScreen()),
      (s.t('tab.learn'), Icons.school_outlined, const LearnScreen()),
      (s.t('tab.mentor'), Icons.forum_outlined, const MentorScreen()),
      (s.t('tab.more'), Icons.more_horiz, const MoreScreen()),
    ];
    return Scaffold(
      appBar: AppBar(title: Text(pages[index].$1), backgroundColor: bandColor(s.band), foregroundColor: Colors.white),
      body: SafeArea(child: pages[index].$3),
      bottomNavigationBar: NavigationBar(
        selectedIndex: index,
        onDestinationSelected: (i) => setState(() => index = i),
        destinations: [for (final p in pages) NavigationDestination(icon: Icon(p.$2), label: p.$1)],
      ),
    );
  }
}
