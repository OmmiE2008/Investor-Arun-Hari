import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';

const queryCategories = ['product_knowledge', 'sales_objection', 'prospecting', 'customer_handling', 'case_study', 'underwriting',
  'policy_servicing', 'claims', 'motivation', 'business_planning', 'other'];

/// Questions to the agent's mentor: ask, follow the thread, reply and rate the answer.
class MentorScreen extends StatelessWidget {
  const MentorScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<List<dynamic>>(
      load: () async => await s.api.get('/v1/mentor/queries') as List,
      builder: (context, list, reload) => ListView(padding: const EdgeInsets.all(16), children: [
        FilledButton.icon(
          icon: const Icon(Icons.add_comment),
          label: Text(s.t('mentor.ask')),
          onPressed: () async {
            final sent = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => const AskSheet());
            if (sent == true) await reload();
          },
        ),
        const SizedBox(height: 12),
        if (list.isEmpty) Padding(padding: const EdgeInsets.all(24), child: Text(s.t('mentor.none'), textAlign: TextAlign.center)),
        for (final q in list.cast<Map>())
          Card(child: ListTile(
            title: Text(q['subject'] as String),
            subtitle: Text('${q['ticket'] ?? ''} · ${s.t('qcat.${q['category']}')}'),
            trailing: Chip(label: Text(s.t('qs.${q['status']}'))),
            onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => QueryScreen(id: q['id'] as String))).then((_) => reload()),
          )),
      ]),
    );
  }
}

class AskSheet extends StatefulWidget {
  const AskSheet({super.key});
  @override
  State<AskSheet> createState() => _AskSheetState();
}

class _AskSheetState extends State<AskSheet> {
  String category = 'other';
  bool urgent = false;
  final body = TextEditingController();

  @override
  void dispose() {
    body.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(context).viewInsets.bottom + 16),
      child: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(s.t('mentor.ask'), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700)),
        const SizedBox(height: 12),
        TextField(controller: body, autofocus: true, minLines: 3, maxLines: 6, onChanged: (_) => setState(() {}), decoration: InputDecoration(hintText: s.t('mentor.question_hint'), border: const OutlineInputBorder())),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: DropdownButtonFormField<String>(
            initialValue: category, isExpanded: true, decoration: InputDecoration(labelText: s.t('mentor.topic')),
            items: [for (final c in queryCategories) DropdownMenuItem(value: c, child: Text(s.t('qcat.$c'), overflow: TextOverflow.ellipsis))],
            onChanged: (v) => setState(() => category = v ?? category),
          )),
          const SizedBox(width: 12),
          Expanded(child: DropdownButtonFormField<bool>(
            initialValue: urgent, isExpanded: true, decoration: InputDecoration(labelText: s.t('mentor.reply_time')),
            items: [DropdownMenuItem(value: false, child: Text(s.t('mentor.reply_normal'), overflow: TextOverflow.ellipsis)), DropdownMenuItem(value: true, child: Text(s.t('mentor.reply_urgent'), overflow: TextOverflow.ellipsis))],
            onChanged: (v) => setState(() => urgent = v ?? false),
          )),
        ]),
        const SizedBox(height: 12),
        FilledButton(style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)), onPressed: body.text.trim().isEmpty ? null : () async {
          try {
            // The first line becomes the subject, so there is only one box to fill in.
            final first = body.text.trim().split('\n').first;
            final subject = first.length > 80 ? '${first.substring(0, 79).trimRight()}…' : first;
            await s.api.post('/v1/mentor/queries', {'category': category, 'subject': subject, 'body': body.text.trim(), 'priority': urgent ? 'Urgent' : 'Normal'});
            if (context.mounted) Navigator.of(context).pop(true);
          } catch (e) {
            if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
          }
        }, child: Text(s.t('mentor.send'))),
      ])),
    );
  }
}

class QueryScreen extends StatefulWidget {
  const QueryScreen({super.key, required this.id});
  final String id;
  @override
  State<QueryScreen> createState() => _QueryScreenState();
}

class _QueryScreenState extends State<QueryScreen> {
  final reply = TextEditingController();
  Key loaderKey = UniqueKey();

  @override
  void dispose() {
    reply.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(),
      body: Loader<Map<String, dynamic>>(
        key: loaderKey,
        load: () async => Map<String, dynamic>.from((await s.api.get('/v1/mentor/queries') as List).cast<Map>().firstWhere((q) => q['id'] == widget.id)),
        builder: (context, q, reload) {
          final closed = q['status'] == 'Resolved' || q['status'] == 'Closed';
          return ListView(padding: const EdgeInsets.all(16), children: [
            Text(q['subject'] as String, style: Theme.of(context).textTheme.titleLarge),
            Text('${q['ticket'] ?? ''} · ${s.t('qs.${q['status']}')}'),
            const SizedBox(height: 12),
            for (final m in (q['messages'] as List).cast<Map>())
              Align(
                alignment: m['fromAgent'] == true ? AlignmentDirectional.centerEnd : AlignmentDirectional.centerStart,
                child: Container(
                  margin: const EdgeInsets.symmetric(vertical: 4),
                  padding: const EdgeInsets.all(10),
                  constraints: const BoxConstraints(maxWidth: 320),
                  decoration: BoxDecoration(color: m['fromAgent'] == true ? const Color(0xFFECECE8) : Colors.grey.shade200, borderRadius: BorderRadius.circular(12)),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(m['authorName'] as String, style: Theme.of(context).textTheme.bodySmall),
                    Text(m['body'] as String),
                  ]),
                ),
              ),
            if (!closed) ...[
              TextField(controller: reply, maxLines: 3, decoration: InputDecoration(hintText: s.t('mentor.reply'))),
              FilledButton(onPressed: () async {
                if (reply.text.trim().isEmpty) return;
                try {
                  await s.api.post('/v1/mentor/queries/${widget.id}/reply', {'body': reply.text.trim()});
                  reply.clear();
                  await reload();
                } catch (e) {
                  if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
                }
              }, child: Text(s.t('mentor.send'))),
            ],
            if (closed && q['rating'] == null)
              Wrap(children: [
                for (var n = 1; n <= 5; n++)
                  IconButton(icon: const Icon(Icons.star_border), tooltip: '$n', onPressed: () async {
                    try {
                      await s.api.post('/v1/mentor/queries/${widget.id}/feedback', {'rating': n});
                    } catch (e) {
        if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
      }
                    await reload();
                  }),
              ]),
            if (q['rating'] != null) Row(children: [for (var n = 1; n <= 5; n++) Icon(n <= (q['rating'] as num) ? Icons.star : Icons.star_border, color: const Color(0xFFC39A4F))]),
          ]);
        },
      ),
    );
  }
}
