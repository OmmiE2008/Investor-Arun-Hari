import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';

/// Ask for a copy of your data, a correction, or deletion of your account (DPDP Act rights).
class PrivacyScreen extends StatefulWidget {
  const PrivacyScreen({super.key});
  @override
  State<PrivacyScreen> createState() => _PrivacyScreenState();
}

class _PrivacyScreenState extends State<PrivacyScreen> {
  int? kind;
  final details = TextEditingController();
  Key key = UniqueKey();

  @override
  void dispose() {
    details.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    const kinds = [(0, 'privacy.export'), (2, 'privacy.correction'), (1, 'privacy.deletion')];
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.privacy'))),
      body: Loader<List<dynamic>>(
        key: key,
        load: () async => await s.api.get('/v1/me/privacy-requests') as List,
        builder: (context, mine, reload) => ListView(padding: const EdgeInsets.all(16), children: [
          Text(s.t('privacy.intro')),
          const SizedBox(height: 8),
          Wrap(spacing: 8, children: [for (final k in kinds) ChoiceChip(label: Text(s.t(k.$2)), selected: kind == k.$1, onSelected: (_) => setState(() => kind = k.$1))]),
          if (kind == 1) Padding(padding: const EdgeInsets.only(top: 8), child: Text(s.t('privacy.deletion_warning'), style: const TextStyle(color: Color(0xFF9C4552)))),
          if (kind != null) ...[
            TextField(controller: details, maxLines: 3, decoration: InputDecoration(labelText: s.t('privacy.details'))),
            const SizedBox(height: 8),
            FilledButton(onPressed: () async {
              try {
                await s.api.post('/v1/me/privacy-requests', {'kind': kind, 'details': details.text.trim().isEmpty ? null : details.text.trim()});
                details.clear();
                setState(() => kind = null);
                await reload();
              } catch (e) {
                if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
              }
            }, child: Text(s.t('privacy.send'))),
          ],
          const SizedBox(height: 16),
          for (final r in mine.cast<Map>())
            Card(child: ListTile(
              title: Text('${r['kind']} · ${r['status']}'),
              subtitle: Text([r['requestedAt'].toString().substring(0, 10), if (r['decisionNote'] != null) r['decisionNote']].join(' · ')),
              trailing: r['status'] == 'Pending'
                  ? TextButton(onPressed: () async {
                      try {
                        await s.api.post('/v1/me/privacy-requests/${r['id']}/cancel');
                      } catch (e) {
        if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
      }
                      await reload();
                    }, child: Text(s.t('privacy.cancel')))
                  : r['canDownload'] == true
                      ? TextButton(onPressed: () async {
                          final data = await s.api.get('/v1/me/privacy-requests/${r['id']}/download');
                          if (!context.mounted) return;
                          await showDialog<void>(context: context, builder: (_) => AlertDialog(
                            title: Text(s.t('privacy.download')),
                            content: SingleChildScrollView(child: SelectableText(data.toString())),
                            actions: [TextButton(onPressed: () => Navigator.pop(context), child: Text(s.t('common.close')))],
                          ));
                        }, child: Text(s.t('privacy.download')))
                      : null,
            )),
        ]),
      ),
    );
  }
}
