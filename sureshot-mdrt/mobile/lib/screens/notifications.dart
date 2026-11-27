import 'package:flutter/material.dart';

import '../app_state.dart';

class NotificationsScreen extends StatelessWidget {
  const NotificationsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.notifications'))),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/notifications') as Map),
        builder: (context, d, reload) {
          final items = ((d['items'] as List?) ?? const []).cast<Map>();
          return ListView(children: [
            if ((d['unread'] as num? ?? 0) > 0)
              Align(alignment: AlignmentDirectional.centerEnd, child: TextButton(onPressed: () async {
                await s.api.post('/v1/notifications/read');
                await reload();
              }, child: Text(s.t('notif.mark_all')))),
            if (items.isEmpty) Padding(padding: const EdgeInsets.all(24), child: Text(s.t('notif.none'), textAlign: TextAlign.center)),
            for (final n in items)
              ListTile(
                leading: Icon(n['read'] == true ? Icons.notifications_none : Icons.notifications_active, color: n['read'] == true ? null : bandColor(s.band)),
                title: Text(n['title'] as String, style: TextStyle(fontWeight: n['read'] == true ? FontWeight.normal : FontWeight.bold)),
                subtitle: Text(n['body'] as String? ?? ''),
                onTap: () async {
                  try {
                    await s.api.post('/v1/notifications/read?id=${n['id']}');
                  } catch (_) {}
                  await reload();
                },
              ),
          ]);
        },
      ),
    );
  }
}
