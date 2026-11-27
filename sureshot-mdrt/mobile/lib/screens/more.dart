import 'package:flutter/material.dart';

import '../app_state.dart';
import 'devices.dart';
import 'notifications.dart';
import 'practice.dart';
import 'privacy.dart';
import 'voice.dart';
import 'webinars.dart';

/// Everything else: practice, voice report, webinars, notifications, privacy, language and sign out.
class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    void open(Widget w) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => w));
    return ListView(children: [
      ListTile(leading: const Icon(Icons.notifications_outlined), title: Text(s.t('more.notifications')), onTap: () => open(const NotificationsScreen())),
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
