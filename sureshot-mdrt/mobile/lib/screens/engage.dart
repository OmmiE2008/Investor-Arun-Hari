import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';
import 'programme.dart';

/// Community, groups, competitions, achievements, the content library, notices and accountability, and settings on mobile.

// ---------------------------------------------------------------- Community (A28–A32)

const postKinds = ['Win', 'Tip', 'Question', 'SuccessStory', 'CustomerExperience', 'SalesLearning', 'ObjectionHandling', 'Motivation', 'Milestone', 'CaseStudy'];
const reactions = {'like': '👍', 'celebrate': '🎉', 'insightful': '💡', 'support': '🤝'};

class CommunityScreen extends StatefulWidget {
  const CommunityScreen({super.key});
  @override
  State<CommunityScreen> createState() => _CommunityScreenState();
}

class _CommunityScreenState extends State<CommunityScreen> {
  String? kind;
  bool mine = false;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final q = [if (kind != null) 'kind=$kind', if (mine) 'locale=${s.locale}'].join('&');
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.community'))),
      floatingActionButton: FloatingActionButton.extended(onPressed: () => _newPost(context, s), icon: const Icon(Icons.edit), label: Text(s.t('comm.new'))),
      body: Column(children: [
        SizedBox(height: 48, child: ListView(scrollDirection: Axis.horizontal, padding: const EdgeInsets.symmetric(horizontal: 8), children: [
          Padding(padding: const EdgeInsets.all(4), child: FilterChip(label: Text(s.t('comm.my_language')), selected: mine, onSelected: (v) => setState(() => mine = v))),
          Padding(padding: const EdgeInsets.all(4), child: ChoiceChip(label: Text(s.t('notif.all')), selected: kind == null, onSelected: (_) => setState(() => kind = null))),
          for (final k in postKinds) Padding(padding: const EdgeInsets.all(4), child: ChoiceChip(label: Text(s.t('kind.$k')), selected: kind == k, onSelected: (_) => setState(() => kind = k))),
        ])),
        Expanded(child: Loader<List<dynamic>>(
          key: ValueKey(q),
          load: () async => await s.api.get('/v1/community/posts${q.isEmpty ? '' : '?$q'}') as List,
          builder: (context, posts, reload) {
            if (posts.isEmpty) return emptyText(s.t('comm.empty'));
            return ListView(padding: const EdgeInsets.fromLTRB(8, 0, 8, 80), children: [
              for (final p in posts.cast<Map>())
                Card(child: InkWell(
                  onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => PostScreen(id: p['id'] as String))).then((_) => reload()),
                  child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Row(children: [
                      Expanded(child: Text('${p['authorName']}${p['city'] != null ? ' · ${p['city']}' : ''}', style: const TextStyle(fontWeight: FontWeight.bold))),
                      if (p['isFeatured'] == true) const Icon(Icons.star, size: 16, color: Color(0xFFC39A4F)),
                      Chip(label: Text(s.t('kind.${p['kind']}')), visualDensity: VisualDensity.compact),
                    ]),
                    Text(p['body'] as String, maxLines: 6, overflow: TextOverflow.ellipsis),
                    if (p['status'] != 'Approved') Text(s.t('status.${p['status']}'), style: const TextStyle(color: Color(0xFFC9964B))),
                    Text('${p['cheers']} ${s.t('comm.reactions')} · ${p['comments']} ${s.t('comm.comments')}', style: Theme.of(context).textTheme.bodySmall),
                  ])),
                )),
            ]);
          },
        )),
      ]),
    );
  }

  Future<void> _newPost(BuildContext context, AppState s) async {
    var k = 'Win';
    var noCustomerData = false;
    final body = TextEditingController();
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => StatefulBuilder(builder: (ctx, set) => Padding(
            padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(ctx).viewInsets.bottom + 16),
            child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              DropdownButton<String>(value: k, isExpanded: true, items: [for (final x in postKinds) DropdownMenuItem(value: x, child: Text(s.t('kind.$x')))], onChanged: (v) => set(() => k = v ?? k)),
              TextField(controller: body, maxLines: 6, maxLength: 2000, decoration: InputDecoration(hintText: s.t('comm.placeholder'))),
              Text(s.t('files.privacy'), style: Theme.of(ctx).textTheme.bodySmall),
              CheckboxListTile(value: noCustomerData, onChanged: (v) => set(() => noCustomerData = v ?? false), title: Text(s.t('comm.no_customer_data'))),
              FilledButton(
                onPressed: !noCustomerData || body.text.trim().length < 5 ? null : () async {
                  await runAction(ctx, s, () => s.api.post('/v1/community/posts', {'kind': k, 'body': body.text.trim()}), done: s.t('comm.sent_for_review'));
                  if (ctx.mounted) Navigator.pop(ctx);
                },
                child: Text(s.t('comm.post')),
              ),
            ]),
          )),
    );
    setState(() {});
  }
}

class PostScreen extends StatelessWidget {
  const PostScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final comment = TextEditingController();
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.community'))),
      body: Loader<List<dynamic>>(
        load: () async => [await s.api.get('/v1/community/posts/$id'), await s.api.get('/v1/community/posts/$id/comments')],
        builder: (context, both, reload) {
          final p = both[0] as Map;
          final comments = (both[1] as List).cast<Map>();
          final counts = (p['reactions'] as Map?) ?? const {};
          Future<void> report(String path) async {
            final reason = TextEditingController();
            final ok = await showDialog<bool>(context: context, builder: (ctx) => AlertDialog(
                  title: Text(s.t('report.title')),
                  content: TextField(controller: reason, decoration: InputDecoration(hintText: s.t('report.reason'))),
                  actions: [TextButton(onPressed: () => Navigator.pop(ctx, false), child: Text(s.t('common.cancel'))), FilledButton(onPressed: () => Navigator.pop(ctx, true), child: Text(s.t('common.send')))],
                ));
            if (ok == true && context.mounted) await runAction(context, s, () => s.api.post(path, {'reason': reason.text.trim()}), done: s.t('report.sent'));
          }

          return ListView(padding: const EdgeInsets.all(12), children: [
            Text('${p['authorName']} · ${s.t('kind.${p['kind']}')}', style: const TextStyle(fontWeight: FontWeight.bold)),
            const SizedBox(height: 6),
            Text(p['body'] as String),
            Wrap(spacing: 6, children: [
              for (final r in reactions.entries)
                ChoiceChip(label: Text('${r.value} ${counts[r.key] ?? 0}'), selected: p['myReaction'] == r.key, onSelected: (_) async {
                  await runAction(context, s, () => s.api.post('/v1/community/posts/$id/react', {'reaction': r.key}));
                  await reload();
                }),
              if (p['mine'] != true) TextButton.icon(onPressed: () => report('/v1/community/posts/$id/report'), icon: const Icon(Icons.flag_outlined, size: 16), label: Text(s.t('report.title'))),
            ]),
            const Divider(),
            for (final c in comments)
              ListTile(
                dense: true,
                title: Text(c['authorName'] as String),
                subtitle: Text(c['body'] as String),
                trailing: c['mine'] == true
                    ? IconButton(icon: const Icon(Icons.delete_outline), onPressed: () async { await runAction(context, s, () => s.api.send('DELETE', '/v1/community/comments/${c['id']}')); await reload(); })
                    : IconButton(icon: const Icon(Icons.flag_outlined), onPressed: () => report('/v1/community/comments/${c['id']}/report')),
              ),
            Row(children: [
              Expanded(child: TextField(controller: comment, decoration: InputDecoration(hintText: s.t('comm.write_comment')))),
              IconButton(icon: const Icon(Icons.send), onPressed: () async {
                if (comment.text.trim().isEmpty) return;
                await runAction(context, s, () => s.api.post('/v1/community/posts/$id/comments', {'body': comment.text.trim()}));
                comment.clear();
                await reload();
              }),
            ]),
          ]);
        },
      ),
    );
  }
}

// ---------------------------------------------------------------- Groups (A33)

class GroupsScreen extends StatelessWidget {
  const GroupsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('groups.title'))),
      body: Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/groups') as List,
        builder: (context, groups, reload) => groups.isEmpty
            ? emptyText(s.t('groups.none'))
            : ListView(children: [
                for (final g in groups.cast<Map>())
                  ListTile(
                    title: Text(g['name'] as String),
                    subtitle: Text(g['description'] as String? ?? ''),
                    trailing: g['hasRoom'] == true ? const Icon(Icons.chevron_right) : null,
                    onTap: g['hasRoom'] == true ? () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => _Room(id: g['id'] as String, name: g['name'] as String))) : null,
                  ),
              ]),
      ),
    );
  }
}

class _Room extends StatelessWidget {
  const _Room({required this.id, required this.name});
  final String id;
  final String name;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final msg = TextEditingController();
    return Scaffold(
      appBar: AppBar(title: Text(name)),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/groups/$id/room') as Map),
        builder: (context, room, reload) => Column(children: [
          if (((room['group'] as Map?)?['pinnedMessage']) != null) Card(child: ListTile(leading: const Icon(Icons.push_pin_outlined), title: Text((room['group'] as Map)['pinnedMessage'] as String))),
          Expanded(child: ListView(children: [
            for (final m in ((room['messages'] as List?) ?? const []).cast<Map>())
              ListTile(dense: true, title: Text(m['author'] as String? ?? ''), subtitle: Text('${m['body']}${m['status'] == 'Pending' ? ' · ${s.t('groups.pending')}' : ''}')),
          ])),
          Padding(padding: const EdgeInsets.all(8), child: Row(children: [
            Expanded(child: TextField(controller: msg, decoration: InputDecoration(hintText: s.t('groups.write')))),
            IconButton(icon: const Icon(Icons.send), onPressed: () async {
              if (msg.text.trim().isEmpty) return;
              await runAction(context, s, () => s.api.post('/v1/groups/$id/room', {'body': msg.text.trim()}), done: s.t('groups.sent'));
              msg.clear();
              await reload();
            }),
          ])),
        ]),
      ),
    );
  }
}

// ---------------------------------------------------------------- Competitions (A34)

class CompetitionsScreen extends StatelessWidget {
  const CompetitionsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.competitions'))),
      body: Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/competitions') as List,
        builder: (context, list, reload) => list.isEmpty
            ? emptyText(s.t('comp.none'))
            : ListView(children: [
                for (final c in list.cast<Map>())
                  ListTile(
                    title: Text(c['name'] as String),
                    subtitle: Text('${s.t('cmetric.${c['metric']}')} · ${shortDate(c['startDate'] as String)} – ${shortDate(c['endDate'] as String)}${c['prize'] != null ? ' · ${c['prize']}' : ''}'),
                    trailing: Chip(label: Text(s.t('comp.${c['state']}', {'date': shortDate(c['startDate'] as String)}))),
                    onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => _Board(comp: c))),
                  ),
              ]),
      ),
    );
  }
}

class _Board extends StatelessWidget {
  const _Board({required this.comp});
  final Map comp;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(comp['name'] as String)),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/competitions/${comp['id']}/leaderboard') as Map),
        builder: (context, b, reload) {
          final rows = (b['top'] as List).cast<Map>();
          final my = b['myRow'] as Map?;
          return ListView(padding: const EdgeInsets.all(12), children: [
            Text('${s.t('comp.metric')}: ${s.t('cmetric.${comp['metric']}')} · ${s.t('comp.mode')}: ${s.t('cmode.${comp['mode'] ?? 'Individual'}')}'),
            if ((comp['rules'] as String?)?.isNotEmpty == true) Padding(padding: const EdgeInsets.symmetric(vertical: 6), child: Text(comp['rules'] as String)),
            Text(s.t('comp.fair_play'), style: Theme.of(context).textTheme.bodySmall),
            if (b['explanation'] != null) Text(b['explanation'] as String, style: Theme.of(context).textTheme.bodySmall),
            if (my != null) Card(child: ListTile(title: Text(s.t('comp.your_rank', {'rank': my['rank']})), trailing: Text('${my['value']}'))),
            for (final r in rows)
              ListTile(
                dense: true,
                leading: Text('${r['rank']}', style: const TextStyle(fontWeight: FontWeight.bold)),
                title: Text('${r['name']}${r['me'] == true ? ' ★' : ''}'),
                subtitle: Text([if (r['city'] != null) r['city'], if (r['disqualified'] == true) s.t('comp.disqualified'), if (r['adjustment'] != null) r['adjustment']].join(' · ')),
                trailing: Text('${r['value']}'),
              ),
            for (final g in ((b['groups'] as List?) ?? const []).cast<Map>())
              ListTile(dense: true, leading: Text('${g['rank']}'), title: Text('${g['name']} (${g['members']})'), trailing: Text('${g['value']}')),
          ]);
        },
      ),
    );
  }
}

// ---------------------------------------------------------------- Achievements (A35)

class AchievementsScreen extends StatelessWidget {
  const AchievementsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('ach.title'))),
      body: Loader<List<dynamic>>(
        load: () async => [await s.api.get('/v1/achievements'), await s.api.get('/v1/achievements/rewards')],
        builder: (context, both, reload) {
          final badges = (both[0] as List).cast<Map>();
          final rewards = (both[1] as List).cast<Map>();
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final a in badges)
              Card(child: ListTile(
                leading: Icon(a['earnedAt'] != null ? Icons.emoji_events : Icons.emoji_events_outlined, color: a['earnedAt'] != null ? const Color(0xFFC39A4F) : null),
                title: Text(a['name'] as String),
                subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(a['description'] as String),
                  const SizedBox(height: 4),
                  LinearProgressIndicator(value: ((a['percent'] as num?) ?? 0) / 100),
                ]),
                trailing: a['earnedAt'] != null ? Text(shortDate(a['earnedAt'] as String)) : Text('${a['current']}/${a['threshold']}'),
              )),
            if (rewards.isNotEmpty) Padding(padding: const EdgeInsets.all(8), child: Text(s.t('ach.rewards'), style: const TextStyle(fontWeight: FontWeight.bold))),
            for (final r in rewards) ListTile(title: Text(r['title'] as String), subtitle: Text(s.t('rkind.${r['kind']}')), trailing: Text(s.t('rstatus.${r['status']}'))),
          ]);
        },
      ),
    );
  }
}

// ---------------------------------------------------------------- Notices and accountability (A36–A38)

class AccountabilityScreen extends StatelessWidget {
  const AccountabilityScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return DefaultTabController(
      length: 4,
      child: Scaffold(
        appBar: AppBar(title: Text(s.t('acc.title')), bottom: TabBar(isScrollable: true, tabs: [
          Tab(text: s.t('more.notices')), Tab(text: s.t('acc.cases')), Tab(text: s.t('acc.policies')), Tab(text: s.t('acc.ledger')),
        ])),
        body: TabBarView(children: [
          Loader<List<dynamic>>(
            load: () async => await s.api.get('/v1/notices') as List,
            builder: (context, list, reload) => list.isEmpty ? emptyText(s.t('notice.none')) : ListView(children: [
              for (final n in list.cast<Map>())
                Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text('${n['kind']} · ${shortDate(n['issuedAt'] as String)} · ${n['status']}', style: const TextStyle(fontWeight: FontWeight.bold)),
                  Text(n['reason'] as String),
                  if (n['decision'] != null) Text(n['decision'] as String),
                  Wrap(spacing: 8, children: [
                    if (n['status'] == 'Open') FilledButton(onPressed: () async { await runAction(context, s, () => s.api.post('/v1/notices/${n['id']}/acknowledge')); await reload(); }, child: Text(s.t('notice.ack'))),
                    if (n['status'] == 'Open' || n['status'] == 'Acknowledged')
                      OutlinedButton(onPressed: () async {
                        final text = await _ask(context, s, s.t('acc.your_appeal'));
                        if (text != null && context.mounted) { await runAction(context, s, () => s.api.post('/v1/notices/${n['id']}/appeal', {'text': text})); await reload(); }
                      }, child: Text(s.t('acc.appeal'))),
                  ]),
                ]))),
            ]),
          ),
          Loader<List<dynamic>>(
            load: () async => await s.api.get('/v1/accountability/cases') as List,
            builder: (context, list, reload) => list.isEmpty ? emptyText(s.t('acc.no_cases')) : ListView(children: [
              Padding(padding: const EdgeInsets.all(12), child: Text(s.t('acc.safeguards'), style: Theme.of(context).textTheme.bodySmall)),
              for (final c in list.cast<Map>())
                Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text('${c['number']} · ${s.t('cstatus.${c['status']}')}', style: const TextStyle(fontWeight: FontWeight.bold)),
                  Text((c['policy'] as Map)['name'] as String),
                  Text(c['summary'] as String),
                  if (c['noticeText'] != null) Text('${s.t('acc.notice')}: ${c['noticeText']}'),
                  if (c['responseDueAt'] != null) Text(s.t('acc.respond_by', {'date': shortDate(c['responseDueAt'] as String)})),
                  Wrap(spacing: 8, children: [
                    if (((c['nextSteps'] as List?) ?? const []).contains('ResponseReceived'))
                      FilledButton(onPressed: () async {
                        final text = await _ask(context, s, s.t('acc.your_response'));
                        if (text != null && context.mounted) { await runAction(context, s, () => s.api.post('/v1/accountability/cases/${c['id']}/respond', {'text': text})); await reload(); }
                      }, child: Text(s.t('acc.respond'))),
                    if (((c['nextSteps'] as List?) ?? const []).contains('AppealPending'))
                      OutlinedButton(onPressed: () async {
                        final text = await _ask(context, s, s.t('acc.your_appeal'));
                        if (text != null && context.mounted) { await runAction(context, s, () => s.api.post('/v1/accountability/cases/${c['id']}/appeal', {'text': text})); await reload(); }
                      }, child: Text(s.t('acc.appeal'))),
                    TextButton(onPressed: () async {
                      final text = await _ask(context, s, s.t('acc.evidence'));
                      if (text != null && context.mounted) { await runAction(context, s, () => s.api.post('/v1/accountability/cases/${c['id']}/evidence', {'description': text, 'fileId': null})); await reload(); }
                    }, child: Text(s.t('acc.add_evidence'))),
                  ]),
                ]))),
            ]),
          ),
          Loader<List<dynamic>>(
            load: () async => await s.api.get('/v1/accountability/policies') as List,
            builder: (context, list, reload) => list.isEmpty ? emptyText(s.t('acc.no_policies')) : ListView(children: [
              for (final p in list.cast<Map>())
                Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text('${p['name']} (${p['code']} v${p['version']})', style: const TextStyle(fontWeight: FontWeight.bold)),
                  Text(p['trigger'] as String),
                  Text('${s.t('conseq.${p['consequence']}')} · ${s.t('acc.days', {'n': p['responseWindowDays']})}'),
                  if (p['accepted'] == true) Chip(label: Text(s.t('acc.accepted')))
                  else FilledButton(onPressed: () async {
                    await runAction(context, s, () => s.api.post('/v1/consents', [{'documentKey': 'policy.${p['code']}', 'version': p['version'], 'accepted': true}]));
                    await reload();
                  }, child: Text(s.t('acc.accept'))),
                ]))),
            ]),
          ),
          Loader<List<dynamic>>(
            load: () async => await s.api.get('/v1/accountability/ledger') as List,
            builder: (context, list, reload) => list.isEmpty ? emptyText(s.t('acc.no_ledger')) : ListView(children: [
              for (final l in list.cast<Map>())
                ListTile(title: Text('${s.t('ltype.${l['type']}')} · ₹${l['amount']}'), subtitle: Text('${l['reference']} · ${shortDate(l['effectiveFrom'] as String)}')),
            ]),
          ),
        ]),
      ),
    );
  }
}

Future<String?> _ask(BuildContext context, AppState s, String title) async {
  final c = TextEditingController();
  final ok = await showDialog<bool>(context: context, builder: (ctx) => AlertDialog(
        title: Text(title),
        content: TextField(controller: c, maxLines: 4, decoration: InputDecoration(hintText: s.t('acc.write'))),
        actions: [TextButton(onPressed: () => Navigator.pop(ctx, false), child: Text(s.t('common.cancel'))), FilledButton(onPressed: () => Navigator.pop(ctx, true), child: Text(s.t('common.send')))],
      ));
  return ok == true && c.text.trim().isNotEmpty ? c.text.trim() : null;
}

// ---------------------------------------------------------------- Library (A26, A27)

class LibraryScreen extends StatelessWidget {
  const LibraryScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('learn.library'))),
      body: Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/library') as List,
        builder: (context, list, reload) => list.isEmpty ? emptyText(s.t('lib.none')) : ListView(children: [
          for (final c in list.cast<Map>())
            ExpansionTile(
              title: Text(c['title'] as String),
              subtitle: Text([s.t('ccat.${c['category'] ?? 'training_document'}'), 'v${c['version'] ?? 1}', c['locale'], if (c['expiresAt'] != null) s.t('lib.expires', {'date': shortDate(c['expiresAt'] as String)})].join(' · ')),
              children: [
                Padding(padding: const EdgeInsets.all(12), child: Text(c['body'] as String? ?? '')),
                Wrap(spacing: 8, children: [
                  OutlinedButton.icon(icon: const Icon(Icons.copy, size: 16), label: Text(s.t('lib.share')), onPressed: () => runAction(context, s, () => s.api.post('/v1/library/${c['id']}/use', {'kind': 'share'}), done: s.t('lib.copied'))),
                ]),
              ],
            ),
        ]),
      ),
    );
  }
}

// ---------------------------------------------------------------- Settings (A07, A40)

class SettingsScreen extends StatelessWidget {
  const SettingsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('set.title'))),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/me/preferences') as Map),
        builder: (context, p, reload) => _Prefs(prefs: p),
      ),
    );
  }
}

class _Prefs extends StatefulWidget {
  const _Prefs({required this.prefs});
  final Map<String, dynamic> prefs;
  @override
  State<_Prefs> createState() => _PrefsState();
}

class _PrefsState extends State<_Prefs> {
  late Map<String, dynamic> p = Map<String, dynamic>.from(widget.prefs);
  final current = TextEditingController();
  final next = TextEditingController();

  Future<void> save(AppState s) => runAction(context, s, () => s.api.put('/v1/me/preferences', p), done: s.t('common.saved'));

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final muted = ((p['mutedCategories'] as List?) ?? const []).cast<String>();
    return ListView(padding: const EdgeInsets.all(12), children: [
      Text(s.t('dev.title'), style: const TextStyle(fontWeight: FontWeight.bold)),
      SwitchListTile(key: const Key('sound'), value: Cues.sound, title: Text(s.t('dev.sound')), secondary: const Icon(Icons.volume_up_outlined), onChanged: (v) { setState(() => Cues.sound = v); s.prefs.write('sound', v ? 'on' : 'off'); if (v) Cues.play(Cue.success); }),
      SwitchListTile(key: const Key('vibration'), value: Cues.vibration, title: Text(s.t('dev.vibration')), secondary: const Icon(Icons.vibration), onChanged: (v) { setState(() => Cues.vibration = v); s.prefs.write('vibration', v ? 'on' : 'off'); if (v) Cues.play(Cue.success); }),
      const Divider(),
      Text(s.t('set.notifications'), style: const TextStyle(fontWeight: FontWeight.bold)),
      SwitchListTile(value: p['push'] != false, title: Text(s.t('set.push')), onChanged: (v) { setState(() => p['push'] = v); save(s); }),
      SwitchListTile(value: p['whatsApp'] == true, title: Text(s.t('set.whatsapp')), subtitle: Text(s.t('set.whatsapp_help')), onChanged: (v) { setState(() => p['whatsApp'] = v); save(s); }),
      ListTile(
        title: Text('${s.t('set.quiet_from')} ${(p['quietFrom'] as String?)?.substring(0, 5) ?? '–'} · ${s.t('set.quiet_to')} ${(p['quietTo'] as String?)?.substring(0, 5) ?? '–'}'),
        trailing: const Icon(Icons.schedule),
        onTap: () async {
          final from = await showTimePicker(context: context, initialTime: const TimeOfDay(hour: 21, minute: 30));
          if (from == null || !context.mounted) return;
          final to = await showTimePicker(context: context, initialTime: const TimeOfDay(hour: 7, minute: 0));
          if (to == null) return;
          String hm(TimeOfDay t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}:00';
          setState(() { p['quietFrom'] = hm(from); p['quietTo'] = hm(to); });
          await save(s);
        },
      ),
      Text(s.t('set.mute')),
      Wrap(spacing: 6, children: [
        for (final c in ['Motivation', 'Reminder', 'Recognition', 'Report', 'Announcement', 'Poke'])
          FilterChip(label: Text(s.t('ncat.$c')), selected: !muted.contains(c), onSelected: (on) {
            setState(() => p['mutedCategories'] = on ? muted.where((x) => x != c).toList() : [...muted, c]);
            save(s);
          }),
      ]),
      const Divider(height: 32),
      Text(s.t('set.password'), style: const TextStyle(fontWeight: FontWeight.bold)),
      TextField(controller: current, obscureText: true, decoration: InputDecoration(labelText: s.t('set.current_pw'))),
      TextField(controller: next, obscureText: true, decoration: InputDecoration(labelText: s.t('set.new_pw'), helperText: s.t('set.pw_rules'))),
      const SizedBox(height: 8),
      FilledButton(onPressed: () => runAction(context, s, () => s.api.post('/v1/auth/password/change', {'currentPassword': current.text, 'newPassword': next.text}), done: s.t('set.pw_changed')), child: Text(s.t('set.change_pw'))),
    ]);
  }
}
