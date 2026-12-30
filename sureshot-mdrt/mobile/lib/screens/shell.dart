import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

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
    final home = index == 0;
    return Scaffold(
      appBar: AppBar(
        backgroundColor: home ? bandDeep(s.band) : pearl,
        foregroundColor: ink,
        systemOverlayStyle: SystemUiOverlayStyle.dark,
        toolbarHeight: 56,
        title: home
            ? Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(s.t('home.hello', {'name': name}), style: const TextStyle(fontFamily: display, fontSize: 19, fontWeight: FontWeight.w700, height: 1.2, color: ink)),
                if (day != null) Text(s.t('home.day_of', {'day': day, 'total': 365}), style: const TextStyle(fontSize: 13, color: quiet, height: 1.3)),
              ])
            : Text(pages[index].$1, style: const TextStyle(fontFamily: display, fontSize: 24, fontWeight: FontWeight.w700, color: ink)),
        actions: [
          if (s.on('notifications'))
            IconButton(tooltip: unread > 0 ? '${s.t('more.notifications')} ($unread)' : s.t('more.notifications'), icon: Badge(isLabelVisible: unread > 0, smallSize: 9, backgroundColor: ringColor(s.band), child: const Icon(Icons.notifications_none)), onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const NotificationsScreen())).then((_) => look())),
        ],
      ),
      body: SafeArea(child: pages[index].$3),
      bottomNavigationBar: NavigationBar(
        selectedIndex: index,
        onDestinationSelected: (i) { Cues.play(Cue.tap); s.openTab(i); },
        destinations: [for (final p in pages) NavigationDestination(icon: Icon(p.$2), label: p.$1)],
      ),
    );
  }
}
