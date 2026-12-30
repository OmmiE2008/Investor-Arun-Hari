import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app_state.dart';
import '../feedback.dart';

/// Webinars: register, join inside the window, watch recordings and rate sessions.
class WebinarsScreen extends StatelessWidget {
  const WebinarsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return DefaultTabController(
      length: 2,
      child: Scaffold(
        appBar: AppBar(title: Text(s.t('more.webinars')), bottom: TabBar(tabs: [Tab(text: s.t('webinar.upcoming')), Tab(text: s.t('webinar.past'))])),
        body: const TabBarView(children: [_WebinarList(past: false), _WebinarList(past: true)]),
      ),
    );
  }
}

class _WebinarList extends StatelessWidget {
  const _WebinarList({required this.past});
  final bool past;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<List<dynamic>>(
      load: () async => await s.api.get(past ? '/v1/webinars/history' : '/v1/webinars') as List,
      builder: (context, list, reload) {
        Future<void> act(Future<dynamic> Function() fn) async {
          try {
            await fn();
          } catch (e) {
            if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
          }
          await reload();
        }

        if (list.isEmpty) return ListView(children: [Padding(padding: const EdgeInsets.all(24), child: Text(s.t('webinar.none'), textAlign: TextAlign.center))]);
        return ListView(padding: const EdgeInsets.all(12), children: [
          for (final w in list.cast<Map>())
            Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Row(children: [
                Expanded(child: Text(w['title'] as String, style: const TextStyle(fontWeight: FontWeight.bold))),
                if (w['mandatory'] == true) Chip(label: Text(s.t('webinar.mandatory'))),
              ]),
              Text('${DateTime.parse(w['startsAt'] as String).toLocal().toString().substring(0, 16)} · ${w['trainer'] ?? ''}'),
              Wrap(spacing: 8, children: [
                if (!past && w['registrationRequired'] == true && w['isRegistered'] != true)
                  FilledButton(onPressed: () => act(() => s.api.post('/v1/webinars/${w['id']}/register')), child: Text(s.t('webinar.register'))),
                if (!past && w['isRegistered'] == true) Chip(label: Text(s.t('webinar.registered'))),
                if (!past && w['canJoin'] == true)
                  FilledButton(onPressed: () => act(() async {
                    final r = await s.api.post('/v1/webinars/${w['id']}/join') as Map;
                    if (r['joinUrl'] != null) await launchUrl(Uri.parse(r['joinUrl'] as String), mode: LaunchMode.externalApplication);
                  }), child: Text(s.t('webinar.join'))),
                if (past && w['attended'] == true) Chip(label: Text(s.t('webinar.attended'))),
                if (past && w['recordingUrl'] != null)
                  OutlinedButton(onPressed: () => launchUrl(Uri.parse(w['recordingUrl'] as String), mode: LaunchMode.externalApplication), child: Text(s.t('webinar.recording'))),
              ]),
              if (past && w['attended'] == true && w['myRating'] == null)
                Row(children: [
                  Text(s.t('webinar.rate')),
                  for (var n = 1; n <= 5; n++)
                    IconButton(icon: const Icon(Icons.star_border), tooltip: '$n', onPressed: () => act(() => s.api.post('/v1/webinars/${w['id']}/feedback', {'rating': n}))),
                ]),
            ]))),
        ]);
      },
    );
  }
}
