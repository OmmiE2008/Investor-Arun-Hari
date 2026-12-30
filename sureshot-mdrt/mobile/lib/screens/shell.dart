import 'dart:async';

import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import '../links.dart';
import 'home.dart';
import 'learn.dart';
import 'mentor.dart';
import 'more.dart';
import 'notifications.dart';
import 'programme.dart';
import 'rewards.dart';

/// Bottom navigation: Home (with today's report), My plan, Learn, Mentor, More.
class Shell extends StatefulWidget {
  const Shell({super.key});
  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> with WidgetsBindingObserver {
  Timer? timer;
  int unread = 0;
  Set<String>? known;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    timer = Timer.periodic(const Duration(seconds: 60), (_) => look());
    WidgetsBinding.instance.addPostFrameCallback((_) => look());
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    timer?.cancel();
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) look();
  }

  /// Sends waiting reports and checks for new messages: every minute, and when the app comes back to the front.
  Future<void> look() async {
    if (!mounted) return;
    final s = AppScope.of(context);
    final r = await s.flushReports();
    if (!mounted) return;
    if (r.refused != null) {
      toast(context, errorText(r.refused!, s), cue: Cue.error);
    } else if (r.sent > 0) {
      toast(context, s.t('report.sent_later'));
      s.loadPoints();
      setState(() => fresh++);
    }
    if (!s.on('notifications')) return;
    try {
      final d = await s.api.get('/v1/notifications');
      if (d is! Map || !mounted) return;
      final items = ((d['items'] as List?) ?? const []).cast<Map>();
      final n = known == null ? null : items.where((x) => x['read'] != true && !known!.contains(x['id'])).firstOrNull;
      known = {...?known, for (final x in items) x['id'] as String};
      setState(() => unread = ((d['unread'] as num?) ?? 0).toInt());
      // A message that arrives while the app is open is shown once. What was already there stays quiet.
      if (n != null) {
        Cues.play(Cue.notify);
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          behavior: SnackBarBehavior.floating, duration: const Duration(seconds: 8),
          content: Text('${n['title']}\n${n['body'] ?? ''}', maxLines: 4, overflow: TextOverflow.ellipsis),
          action: SnackBarAction(label: s.t('notif.open'), onPressed: () { if (mounted) openLink(context, (n['link'] as String?) ?? '/home'); }),
        ));
      }
    } catch (_) {
      // Offline: the next check tries again.
    }
  }

  /// Changes when home has to load again.
  int fresh = 0;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final index = s.tab;
    final name = ((s.me?['fullName'] as String?) ?? '').split(' ').first;
    final cohort = s.me?['cohort'] as Map?;
    final day = cohort?['programmeDay'];
    final pages = <(String, IconData, Widget)>[
      (s.t('tab.home'), Icons.home_outlined, HomeScreen(key: ValueKey(fresh), onTab: s.openTab)),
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
          if (s.points != null) TextButton.icon(
            icon: const Icon(Icons.auto_awesome_outlined, size: 18, color: Color(0xFFA15C00)),
            label: Text('${s.points!['balance']}', semanticsLabel: s.t('pts.short', {'n': s.points!['balance']}), style: const TextStyle(fontWeight: FontWeight.w800)),
            onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const RewardsScreen())),
          ),
          if (s.on('notifications'))
            IconButton(tooltip: s.t('more.notifications'), icon: Badge.count(count: unread, isLabelVisible: unread > 0, child: const Icon(Icons.notifications_none)), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const NotificationsScreen())).then((_) => look())),
        ],
      ),
      body: SafeArea(child: pages[index].$3),
      bottomNavigationBar: NavigationBar(
        height: 64,
        selectedIndex: index,
        onDestinationSelected: (i) { Cues.play(Cue.tap); s.openTab(i); },
        destinations: [for (final p in pages) NavigationDestination(icon: Icon(p.$2), label: p.$1)],
      ),
    );
  }
}
