import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';

/// Phones and browsers signed in to this account, with sign-out of any one of them.
class DevicesScreen extends StatelessWidget {
  const DevicesScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.devices'))),
      body: Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/me/sessions') as List,
        builder: (context, list, reload) => ListView(padding: const EdgeInsets.all(16), children: [
          Text(s.t('devices.intro')),
          const SizedBox(height: 8),
          for (final d in list.cast<Map>())
            Card(child: ListTile(
              leading: Icon(d['current'] == true ? Icons.smartphone : Icons.devices_other),
              title: Text('${d['deviceName'] ?? '–'}${d['current'] == true ? ' · ${s.t('devices.this')}' : ''}'),
              subtitle: Text(DateTime.parse(d['lastUsedAt'] as String).toLocal().toString().substring(0, 16)),
              trailing: d['current'] == true ? null : TextButton(
                onPressed: () async {
                  try {
                    await s.api.send('DELETE', '/v1/me/sessions/${d['familyId']}');
                  } catch (e) {
                    if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
                  }
                  await reload();
                },
                child: Text(s.t('devices.signout')),
              ),
            )),
        ]),
      ),
    );
  }
}
