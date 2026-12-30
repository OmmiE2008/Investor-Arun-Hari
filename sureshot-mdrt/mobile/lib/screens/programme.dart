import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';

/// Daily execution, goals, the assessment, the calendar and leave on mobile. Same API and rules as the web app.

String isoDate(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// ₹6,00,000: Indian digit grouping.
String rupees(num n) {
  final d = n.round().toString();
  if (d.length <= 3) return '₹$d';
  final head = d.substring(0, d.length - 3).replaceAllMapped(RegExp(r'\B(?=(\d{2})+$)'), (_) => ',');
  return '₹$head,${d.substring(d.length - 3)}';
}

String shortDate(String iso) {
  final d = DateTime.parse(iso.length == 10 ? '${iso}T00:00:00' : iso).toLocal();
  const m = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  return '${d.day} ${m[d.month - 1]}';
}

Widget emptyText(String text) => ListView(children: [Padding(padding: const EdgeInsets.all(24), child: Text(text, textAlign: TextAlign.center))]);

Future<void> runAction(BuildContext context, AppState s, Future<dynamic> Function() fn, {String? done}) async {
  try {
    await fn();
    if (context.mounted && done != null) toast(context, done);
  } catch (e) {
    if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
  }
}

// ---------------------------------------------------------------- Daily tasks (A17)

class TasksScreen extends StatefulWidget {
  const TasksScreen({super.key});
  @override
  State<TasksScreen> createState() => _TasksScreenState();
}

class _TasksScreenState extends State<TasksScreen> {
  DateTime date = DateTime.now();

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final days = [for (var i = 6; i >= 0; i--) DateTime.now().subtract(Duration(days: i))];
    return Scaffold(
      appBar: AppBar(title: Text(s.t('tasks.title'))),
      body: Column(children: [
        SizedBox(
          height: 52,
          child: ListView(scrollDirection: Axis.horizontal, padding: const EdgeInsets.symmetric(horizontal: 8), children: [
            for (final d in days)
              Padding(
                padding: const EdgeInsets.all(4),
                child: ChoiceChip(label: Text(shortDate(isoDate(d))), selected: isoDate(d) == isoDate(date), onSelected: (_) => setState(() => date = d)),
              ),
          ]),
        ),
        Expanded(
          child: Loader<Map<String, dynamic>>(
            key: ValueKey(isoDate(date)),
            load: () async => Map<String, dynamic>.from(await s.api.get('/v1/daily/tasks?date=${isoDate(date)}') as Map),
            builder: (context, day, reload) => _TaskDay(day: day, reload: reload),
          ),
        ),
      ]),
    );
  }
}

class _TaskDay extends StatelessWidget {
  const _TaskDay({required this.day, required this.reload});
  final Map<String, dynamic> day;
  final Future<void> Function() reload;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final tasks = (day['tasks'] as List).cast<Map>();
    final editable = day['editable'] == true;
    Future<void> save(Map task, Map<String, Object?> change) async {
      await runAction(context, s, () => s.api.put('/v1/daily/tasks', {
            'date': day['date'],
            'tasks': [{'taskId': task['id'], ...change}],
          }));
      await reload();
    }

    if (tasks.isEmpty) return emptyText(s.t('tasks.none'));
    return ListView(padding: const EdgeInsets.all(12), children: [
      Card(
        child: ListTile(
          title: Text(s.t('tasks.score')),
          subtitle: Text('${day['earned']} / ${day['possible']}'),
          trailing: Text(day['score'] == null ? '–' : '${day['score']}%', style: const TextStyle(fontSize: 24, fontWeight: FontWeight.bold)),
        ),
      ),
      if (!editable) Padding(padding: const EdgeInsets.all(8), child: Text(s.t('tasks.closed_help'))),
      for (final section in ['Morning', 'Afternoon', 'Evening']) ...[
        if (tasks.any((t) => t['section'] == section)) Padding(padding: const EdgeInsets.fromLTRB(4, 12, 4, 4), child: Text(s.t('tasks.$section'), style: const TextStyle(fontWeight: FontWeight.bold))),
        for (final t in tasks.where((t) => t['section'] == section))
          Card(
            child: Padding(
              padding: const EdgeInsets.all(10),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Row(children: [
                  if (t['type'] == 'Checkbox')
                    Checkbox(value: t['done'] == true, onChanged: editable ? (v) => save(t, {'done': v}) : null),
                  Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(t['title'] as String, style: const TextStyle(fontWeight: FontWeight.w600)),
                    Text([
                      if (t['dueTime'] != null) '${s.t('tasks.due')} ${(t['dueTime'] as String).substring(0, 5)}',
                      if (t['target'] != null) '${t['value'] ?? 0} / ${t['target']} ${t['unit'] ?? ''}',
                      '${s.t('tasks.weight')} ${t['weight']}',
                      if (t['applicable'] == false) s.t('tasks.not_applicable'),
                    ].join(' · '), style: Theme.of(context).textTheme.bodySmall),
                  ])),
                  if (t['completion'] != null) Text('${((t['completion'] as num) * 100).round()}%'),
                ]),
                if (t['help'] != null) Text(t['help'] as String, style: Theme.of(context).textTheme.bodySmall),
                if (t['type'] == 'Numeric' || t['type'] == 'Duration')
                  _NumberField(initial: (t['value'] as num?)?.toString() ?? '', enabled: editable, suffix: t['unit'] as String? ?? (t['type'] == 'Duration' ? s.t('tasks.min') : null),
                      onSave: (v) => save(t, {'value': v})),
                if (t['type'] == 'Notes' || t['type'] == 'Evidence' || t['evidenceRequired'] == true)
                  _TextSave(initial: (t['type'] == 'Notes' ? t['notes'] : t['evidenceNote']) as String? ?? '', enabled: editable,
                      label: t['type'] == 'Notes' ? s.t('tasks.notes') : s.t('tasks.evidence_note'),
                      onSave: (v) => save(t, t['type'] == 'Notes' ? {'notes': v} : {'evidenceNote': v})),
              ]),
            ),
          ),
      ],
    ]);
  }
}

class _NumberField extends StatefulWidget {
  const _NumberField({required this.initial, required this.enabled, required this.onSave, this.suffix});
  final String initial;
  final bool enabled;
  final String? suffix;
  final void Function(num) onSave;
  @override
  State<_NumberField> createState() => _NumberFieldState();
}

class _NumberFieldState extends State<_NumberField> {
  late final c = TextEditingController(text: widget.initial);
  @override
  Widget build(BuildContext context) => TextField(
        controller: c,
        enabled: widget.enabled,
        keyboardType: TextInputType.number,
        decoration: InputDecoration(suffixText: widget.suffix, isDense: true),
        onSubmitted: (v) => num.tryParse(v) is num ? widget.onSave(num.parse(v)) : null,
        onTapOutside: (_) => num.tryParse(c.text) is num && c.text != widget.initial ? widget.onSave(num.parse(c.text)) : null,
      );
}

class _TextSave extends StatefulWidget {
  const _TextSave({required this.initial, required this.enabled, required this.label, required this.onSave});
  final String initial;
  final bool enabled;
  final String label;
  final void Function(String) onSave;
  @override
  State<_TextSave> createState() => _TextSaveState();
}

class _TextSaveState extends State<_TextSave> {
  late final c = TextEditingController(text: widget.initial);
  @override
  Widget build(BuildContext context) => TextField(
        controller: c,
        enabled: widget.enabled,
        maxLines: 2,
        decoration: InputDecoration(labelText: widget.label, isDense: true),
        onTapOutside: (_) => c.text != widget.initial ? widget.onSave(c.text) : null,
      );
}

// ---------------------------------------------------------------- Discipline (A19)

class DisciplineScreen extends StatelessWidget {
  const DisciplineScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('disc.title'))),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/daily/discipline') as Map),
        builder: (context, d, reload) {
          final missed = <String, List<Map>>{};
          for (final m in ((d['missedTasks'] as List?) ?? const []).cast<Map>()) {
            (missed[m['title'] as String] ??= []).add(m);
          }
          // The same task is often missed on several days, so say it once with the count, worst first.
          final worst = missed.entries.toList()..sort((a, b) => b.value.length.compareTo(a.value.length));
          Widget dial(String key, num? v) => Expanded(child: Column(children: [
                RingChart(label: s.t(key), center: v == null ? '–' : '$v', size: 68, stroke: 7, fontSize: 16, textColor: Colors.black87, track: const Color(0xFFE9E6E4),
                    rings: [(percent: (v ?? 0).toDouble(), color: (v ?? 0) >= 80 ? const Color(0xFF1D7A3A) : (v ?? 0) >= 50 ? const Color(0xFFD98200) : const Color(0xFFC8102E))]),
                const SizedBox(height: 6),
                Text(s.t(key), textAlign: TextAlign.center, style: const TextStyle(fontSize: 12.5, fontWeight: FontWeight.w600)),
              ]));
          Widget count(String key, Object? n, Color c) => Text(s.t(key, {'n': n}), style: TextStyle(fontWeight: FontWeight.w700, color: c));
          Widget part(Object? n, Color c) => Expanded(flex: ((n as num?) ?? 0).toInt(), child: Container(height: 14, color: c));
          const ok = Color(0xFF1D7A3A), late = Color(0xFFD98200), bad = Color(0xFFC8102E);
          return ListView(padding: const EdgeInsets.all(12), children: [
            Card(child: Padding(padding: const EdgeInsets.all(12), child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              dial('disc.today', d['today'] as num?), dial('disc.week', d['week'] as num?), dial('disc.month', d['month'] as num?), dial('disc.overall', d['score'] as num?),
            ]))),
            Card(child: Padding(padding: const EdgeInsets.all(14), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Row(children: [const Icon(Icons.local_fire_department_outlined, size: 20), const SizedBox(width: 6), Text(s.t('disc.streak', {'n': d['streak']}), style: const TextStyle(fontWeight: FontWeight.w800))]),
              const SizedBox(height: 10),
              ClipRRect(borderRadius: BorderRadius.circular(7), child: Row(children: [for (final (n, c) in [(d['onTime'], ok), (d['late'], late), (d['missed'], bad)]) if (((n as num?) ?? 0) > 0) part(n, c)])),
              const SizedBox(height: 6),
              Wrap(alignment: WrapAlignment.spaceBetween, spacing: 12, children: [count('disc.on_time', d['onTime'], ok), count('disc.late', d['late'], const Color(0xFFA15C00)), count('disc.missed', d['missed'], bad)]),
            ]))),
            Card(child: Padding(padding: const EdgeInsets.all(14), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text(s.t('disc.missed_tasks'), style: const TextStyle(fontWeight: FontWeight.w800)),
              if (worst.isEmpty) Text(s.t('disc.no_missed')),
              for (final e in worst.take(7)) Padding(padding: const EdgeInsets.only(top: 8), child: Row(children: [Expanded(child: Text(e.key)), Text(e.value.length == 1 ? shortDate(e.value.first['date'] as String) : s.t('disc.times', {'n': e.value.length}), style: const TextStyle(fontWeight: FontWeight.bold))])),
            ]))),
            Card(child: ExpansionTile(shape: const Border(), title: Text(s.t('disc.how')), childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 12), children: [Text(s.t('disc.formula')), const SizedBox(height: 6), Text(s.t('disc.units', {'earned': d['earned'], 'possible': d['possible']}))])),
          ]);
        },
      ),
    );
  }
}

// ---------------------------------------------------------------- History and corrections (A18, A39)

class HistoryScreen extends StatefulWidget {
  const HistoryScreen({super.key});
  @override
  State<HistoryScreen> createState() => _HistoryScreenState();
}

class _HistoryScreenState extends State<HistoryScreen> {
  int days = 30;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return DefaultTabController(
      length: 2,
      child: Scaffold(
        appBar: AppBar(title: Text(s.t('hist.title')), bottom: TabBar(tabs: [Tab(text: s.t('hist.title')), Tab(text: s.t('hist.corrections'))])),
        body: TabBarView(children: [
          Column(children: [
            Wrap(spacing: 6, children: [
              for (final n in [7, 30, 90, 365]) ChoiceChip(label: Text(s.t('hist.last_days', {'n': n})), selected: days == n, onSelected: (_) => setState(() => days = n)),
            ]),
            Expanded(child: Loader<List<dynamic>>(
              key: ValueKey(days),
              load: () async => await s.api.get('/v1/daily/reports?days=$days') as List,
              builder: (context, list, reload) {
                if (list.isEmpty) return emptyText(s.t('hist.none'));
                return ListView(children: [
                  for (final r in list.cast<Map>())
                    ListTile(
                      title: Text('${shortDate(r['date'] as String)} · ${s.t('status.${r['status']}')}'),
                      subtitle: Text((r['values'] as Map).entries.where((e) => (e.value as num) > 0).map((e) => '${s.t('act.${e.key}')} ${e.value}').join(' · ')),
                      trailing: r['editable'] == true ? null : TextButton(onPressed: () => _correct(context, s, r), child: Text(s.t('hist.correct'))),
                    ),
                ]);
              },
            )),
          ]),
          Loader<List<dynamic>>(
            load: () async => await s.api.get('/v1/daily/corrections') as List,
            builder: (context, list, reload) {
              if (list.isEmpty) return emptyText(s.t('hist.no_corrections'));
              return ListView(children: [
                for (final c in list.cast<Map>())
                  ListTile(
                    title: Text('${shortDate(c['date'] as String)} · ${s.t('status.${c['status']}')}'),
                    subtitle: Text('${c['reason']}${c['decisionNote'] != null ? '\n${c['decisionNote']}' : ''}'),
                  ),
              ]);
            },
          ),
        ]),
      ),
    );
  }

  Future<void> _correct(BuildContext context, AppState s, Map report) async {
    final values = Map<String, num>.from(report['values'] as Map);
    final controllers = {for (final e in values.entries) e.key: TextEditingController(text: '${e.value}')};
    final reason = TextEditingController();
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => Padding(
        padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(ctx).viewInsets.bottom + 16),
        child: ListView(shrinkWrap: true, children: [
          Text(s.t('hist.request_correction'), style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 18)),
          Text(s.t('hist.correction_help')),
          for (final e in controllers.entries)
            TextField(controller: e.value, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: s.t('act.${e.key}'))),
          TextField(controller: reason, maxLines: 3, decoration: InputDecoration(labelText: s.t('hist.reason'))),
          const SizedBox(height: 12),
          FilledButton(
            onPressed: () async {
              await runAction(ctx, s, () => s.api.post('/v1/daily/corrections', {
                    'date': report['date'],
                    'values': {for (final e in controllers.entries) e.key: num.tryParse(e.value.text) ?? 0},
                    'reason': reason.text.trim(),
                  }), done: s.t('hist.correction_sent'));
              if (ctx.mounted) Navigator.pop(ctx);
            },
            child: Text(s.t('hist.request_correction')),
          ),
        ]),
      ),
    );
  }
}

// ---------------------------------------------------------------- Calendar (A15) and leave (A16)

class CalendarScreen extends StatelessWidget {
  const CalendarScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final from = DateTime.now().subtract(const Duration(days: 7));
    final to = DateTime.now().add(const Duration(days: 30));
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.calendar'))),
      body: Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/daily/calendar?from=${isoDate(from)}&to=${isoDate(to)}') as List,
        builder: (context, days, reload) {
          final withEvents = days.cast<Map>().where((d) => (d['events'] as List).isNotEmpty || d['state'] == 'Leave' || d['state'] == 'Holiday').toList();
          if (withEvents.isEmpty) return emptyText(s.t('cal.empty'));
          return ListView(children: [
            for (final d in withEvents) ...[
              Padding(padding: const EdgeInsets.fromLTRB(16, 12, 16, 4), child: Text('${shortDate(d['date'] as String)}${d['programmeDay'] != null ? ' · ${s.t('home.day', {'n': d['programmeDay']})}' : ''}', style: const TextStyle(fontWeight: FontWeight.bold))),
              for (final e in (d['events'] as List).cast<Map>())
                ListTile(
                  dense: true,
                  leading: Icon(e['kind'] == 'Webinar' ? Icons.video_call_outlined : e['kind'] == 'Holiday' ? Icons.beach_access : e['kind'] == 'Deadline' ? Icons.flag_outlined : Icons.event),
                  title: Text(e['title'] as String),
                  subtitle: Text([if (e['startTime'] != null) (e['startTime'] as String).substring(0, 5), if (e['mandatory'] == true) s.t('webinar.mandatory'), if (e['attended'] == true) s.t('webinar.attended')].join(' · ')),
                  trailing: e['joinUrl'] != null ? IconButton(icon: const Icon(Icons.open_in_new), onPressed: () async {
                    await runAction(context, s, () => s.api.post('/v1/daily/events/${e['id']}/attend'));
                    await launchUrl(Uri.parse(e['joinUrl'] as String), mode: LaunchMode.externalApplication);
                  }) : null,
                ),
            ],
          ]);
        },
      ),
    );
  }
}

class LeaveScreen extends StatelessWidget {
  const LeaveScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(s.t('more.leave'))),
      body: Loader<List<dynamic>>(
        load: () async => [await s.api.get('/v1/leave/balance'), await s.api.get('/v1/leave')],
        builder: (context, both, reload) {
          final b = both[0] as Map;
          final list = (both[1] as List).cast<Map>();
          return ListView(padding: const EdgeInsets.all(12), children: [
            Card(child: ListTile(
              title: Text(s.t('leave.remaining')),
              subtitle: Text(s.t('leave.balance_line', {'year': b['allowancePerYear'], 'month': b['allowancePerMonth'], 'used': b['used'], 'pending': b['pending']})),
              trailing: Text('${b['remaining']}', style: const TextStyle(fontSize: 26, fontWeight: FontWeight.bold)),
            )),
            Text(s.t('leave.rule'), style: Theme.of(context).textTheme.bodySmall),
            const SizedBox(height: 8),
            FilledButton.icon(onPressed: () => _apply(context, s, reload), icon: const Icon(Icons.add), label: Text(s.t('leave.apply'))),
            for (final l in list)
              ListTile(
                title: Text('${shortDate(l['from'] as String)} – ${shortDate(l['to'] as String)} · ${l['days']}'),
                subtitle: Text('${l['reason']}${l['decisionNote'] != null ? '\n${l['decisionNote']}' : ''}'),
                trailing: l['status'] == 'Pending'
                    ? TextButton(onPressed: () async { await runAction(context, s, () => s.api.post('/v1/leave/${l['id']}/cancel')); await reload(); }, child: Text(s.t('leave.cancel')))
                    : Text(s.t('status.${l['status']}')),
              ),
          ]);
        },
      ),
    );
  }

  Future<void> _apply(BuildContext context, AppState s, Future<void> Function() reload) async {
    DateTimeRange? range;
    final reason = TextEditingController();
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => StatefulBuilder(builder: (ctx, set) => Padding(
            padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(ctx).viewInsets.bottom + 16),
            child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              OutlinedButton(
                onPressed: () async {
                  final r = await showDateRangePicker(context: ctx, firstDate: DateTime.now(), lastDate: DateTime.now().add(const Duration(days: 365)));
                  if (r != null) set(() => range = r);
                },
                child: Text(range == null ? s.t('leave.from') : '${shortDate(isoDate(range!.start))} – ${shortDate(isoDate(range!.end))}'),
              ),
              TextField(controller: reason, decoration: InputDecoration(labelText: s.t('leave.reason'))),
              const SizedBox(height: 12),
              FilledButton(
                onPressed: range == null ? null : () async {
                  await runAction(ctx, s, () => s.api.post('/v1/leave', {'from': isoDate(range!.start), 'to': isoDate(range!.end), 'reason': reason.text.trim()}), done: s.t('common.saved'));
                  if (ctx.mounted) Navigator.pop(ctx);
                },
                child: Text(s.t('leave.apply')),
              ),
            ]),
          )),
    );
    await reload();
  }
}

// ---------------------------------------------------------------- Goals (A13, A14)

class GoalsScreen extends StatelessWidget {
  const GoalsScreen({super.key, this.embedded = false});

  /// True inside the My plan tab, which already has a title bar.
  final bool embedded;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final body = Loader<Map<String, dynamic>>(
      load: () async => Map<String, dynamic>.from(await s.api.get('/v1/goals') as Map),
      builder: (context, g, reload) => g['current'] == null ? _GoalForm(goals: g, reload: reload) : _LockedGoals(goals: g, reload: reload),
    );
    return embedded ? body : Scaffold(appBar: AppBar(title: Text(s.t('goals.title'))), body: body);
  }
}

/// Same formula as the API planner: target / average premium / close rate / meeting-to-presentation / contact rate.
Map<String, num> planGoals(num target, num average, num close, num presentation, num contact) {
  final policies = (target / math.max(1, average)).ceil();
  final presentations = (policies / math.max(0.01, close)).ceil();
  final meetings = (presentations / math.max(0.01, presentation)).ceil();
  final prospects = (meetings / math.max(0.01, contact)).ceil();
  return {'annual_fyp': target, 'annual_policies': policies, 'weekly_presentations': (presentations / 48).ceil(), 'weekly_meetings': (meetings / 48).ceil(), 'daily_prospects': (prospects / 288).ceil()};
}

/// The yearly path from new names to closed policies.
Widget goalFunnel(AppState s, Map v) {
  num n(String k) => (v[k] as num?) ?? 0;
  return Funnel(steps: [
    (code: 'prospects', label: s.t('act.prospects'), value: s.t('rate.day', {'n': n('daily_prospects')}), yearly: n('daily_prospects') * 288),
    (code: 'meetings', label: s.t('act.meetings'), value: s.t('rate.week', {'n': n('weekly_meetings')}), yearly: n('weekly_meetings') * 48),
    (code: 'presentations', label: s.t('act.presentations'), value: s.t('rate.week', {'n': n('weekly_presentations')}), yearly: n('weekly_presentations') * 48),
    (code: 'policies', label: s.t('rate.policies'), value: s.t('rate.year', {'n': n('annual_policies')}), yearly: n('annual_policies')),
  ]);
}

const _inFunnel = {'annual_fyp', 'annual_policies', 'weekly_presentations', 'weekly_meetings', 'daily_prospects'};

String metricName(Map m, String locale) => ((m['nameI18n'] as Map?)?[locale] ?? m['name']) as String;

class _GoalForm extends StatefulWidget {
  const _GoalForm({required this.goals, required this.reload});
  final Map<String, dynamic> goals;
  final Future<void> Function() reload;
  @override
  State<_GoalForm> createState() => _GoalFormState();
}

class _GoalFormState extends State<_GoalForm> {
  late final Map defaults = (widget.goals['defaults'] as Map?) ?? const {};
  late final Map draft = (widget.goals['draft'] as Map?) ?? const {};
  late num target = (draft['annual_fyp'] as num?) ?? 1200000, average = (defaults['averagePremium'] as num?) ?? 30000;
  late double close = ((((defaults['closeRate'] as num?) ?? 0.3) * 10).round()).clamp(1, 10).toDouble();
  late final num presentation = (defaults['presentationRate'] as num?) ?? 0.6, contact = (defaults['contactRate'] as num?) ?? 0.5;
  late final Map<String, num> values = {...planGoals(target, average, close / 10, presentation, contact), for (final e in draft.entries) e.key as String: e.value as num};
  late final targetText = TextEditingController(text: '${target.round()}'), averageText = TextEditingController(text: '${average.round()}');
  late final Map<String, TextEditingController> own = {for (final m in (widget.goals['metrics'] as List).cast<Map>()) if (m['code'] != 'annual_fyp') m['code'] as String: TextEditingController(text: '${values[m['code']] ?? ''}')};
  bool agree = false;

  @override
  void dispose() {
    for (final t in [targetText, averageText, ...own.values]) {
      t.dispose();
    }
    super.dispose();
  }

  void replan(AppState s) {
    setState(() => values.addAll(planGoals(target, average, close / 10, presentation, contact)));
    for (final e in own.entries) {
      if (values[e.key] != null) e.value.text = '${values[e.key]}';
    }
    keep(s);
  }

  void keep(AppState s) => s.api.put('/v1/goals/draft', values).catchError((_) => null);

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    Widget number(TextEditingController c, String label, void Function(num) set, {TextStyle? style}) => TextField(
          controller: c, keyboardType: TextInputType.number, inputFormatters: [FilteringTextInputFormatter.digitsOnly], style: style,
          decoration: InputDecoration(labelText: label), onChanged: (v) => set(num.tryParse(v) ?? 0),
        );
    return ListView(padding: const EdgeInsets.all(12), children: [
      Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        number(targetText, s.t('planner.target'), (v) { target = v; replan(s); }, style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
        const SizedBox(height: 8),
        Wrap(spacing: 8, children: [
          for (final v in [600000, 1200000, 2500000, 5000000])
            ChoiceChip(label: Text('₹${v ~/ 100000}L'), selected: target == v, showCheckmark: false, onSelected: (_) { target = v; targetText.text = '$v'; replan(s); }),
        ]),
        number(averageText, s.t('planner.avg_short'), (v) { average = v; replan(s); }),
        const SizedBox(height: 12),
        Text(s.t('planner.close_short', {'n': close.round()})),
        Slider(value: close, min: 1, max: 10, divisions: 9, label: '${close.round()}', onChanged: (v) { close = v; replan(s); }),
      ]))),
      const SizedBox(height: 8),
      Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(s.t('planner.result'), style: const TextStyle(fontWeight: FontWeight.w800)),
        goalFunnel(s, values),
        ExpansionTile(tilePadding: EdgeInsets.zero, shape: const Border(), title: Text(s.t('planner.adjust')), children: [
          for (final m in (widget.goals['metrics'] as List).cast<Map>())
            if (own[m['code']] != null)
              number(own[m['code']]!, metricName(m, s.locale), (v) {
                setState(() => own[m['code']]!.text.isEmpty && !_inFunnel.contains(m['code']) ? values.remove(m['code']) : values[m['code'] as String] = v);
                keep(s);
              }),
        ]),
      ]))),
      CheckboxListTile(contentPadding: EdgeInsets.zero, controlAffinity: ListTileControlAffinity.leading, value: agree, onChanged: (v) => setState(() => agree = v ?? false), title: Text(s.t('goals.declaration'), style: const TextStyle(fontSize: 14))),
      FilledButton(
        style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)),
        onPressed: agree ? () async {
          await runAction(context, s, () => s.api.post('/v1/goals/submit', {'values': values, 'declarationAccepted': true,
                'plan': {'annualPremium': target, 'averagePremium': average, 'closeRate': close / 10, 'presentationRate': presentation, 'contactRate': contact}}), done: s.t('common.saved'));
          await widget.reload();
        } : null,
        child: Text(s.t('goals.lock')),
      ),
      const SizedBox(height: 8),
      Text(s.t('planner.projection'), style: Theme.of(context).textTheme.bodySmall),
    ]);
  }
}

class _LockedGoals extends StatelessWidget {
  const _LockedGoals({required this.goals, required this.reload});
  final Map<String, dynamic> goals;
  final Future<void> Function() reload;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final cur = goals['current'] as Map;
    final metrics = (goals['metrics'] as List).cast<Map>();
    final pending = goals['pendingReset'] as Map?;
    return ListView(padding: const EdgeInsets.all(12), children: [
      Card(margin: EdgeInsets.zero, child: Padding(padding: const EdgeInsets.all(14), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(rupees((cur['values'] as Map)['annual_fyp'] as num? ?? 0), style: const TextStyle(fontSize: 26, fontWeight: FontWeight.w800, height: 1.2)),
        Text(s.t('goals.year_target')),
        const SizedBox(height: 8),
        goalFunnel(s, cur['values'] as Map),
        for (final m in metrics)
          if (!_inFunnel.contains(m['code']) && (cur['values'] as Map)[m['code']] != null)
            Padding(padding: const EdgeInsets.only(top: 6), child: Row(children: [Expanded(child: Text(metricName(m, s.locale))), Text('${(cur['values'] as Map)[m['code']]}', style: const TextStyle(fontWeight: FontWeight.bold))])),
      ]))),
      const SizedBox(height: 8),
      Text(s.t('goals.locked_on', {'date': shortDate(cur['lockedAt'] as String), 'v': cur['version']}), style: Theme.of(context).textTheme.bodySmall),
      Text(s.t('goals.not_mdrt'), style: Theme.of(context).textTheme.bodySmall),
      if (pending != null) Card(child: ListTile(title: Text(s.t('goals.reset_pending')), subtitle: Text(pending['reason'] as String))),
      if (pending == null)
        OutlinedButton(onPressed: () => _reset(context, s, cur, metrics), child: Text(s.t('goals.request_reset'))),
      const SizedBox(height: 12),
      Loader<List<dynamic>>(
        load: () async => await s.api.get('/v1/goals/history') as List,
        builder: (context, list, _) => list.isEmpty ? const SizedBox() : Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(s.t('goals.history'), style: const TextStyle(fontWeight: FontWeight.bold)),
          for (final v in list.cast<Map>())
            ListTile(dense: true, title: Text('v${v['version']} · ${shortDate(v['lockedAt'] as String)}'),
                subtitle: Text((v['values'] as Map).entries.map((e) => '${e.key.replaceAll('_', ' ')}: ${e.value}').join(' · '))),
        ]),
      ),
    ]);
  }

  Future<void> _reset(BuildContext context, AppState s, Map cur, List<Map> metrics) async {
    final reason = TextEditingController();
    final c = {for (final m in metrics) m['code'] as String: TextEditingController(text: '${(cur['values'] as Map)[m['code']] ?? ''}')};
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => Padding(
        padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(ctx).viewInsets.bottom + 16),
        child: ListView(shrinkWrap: true, children: [
          Text(s.t('goals.request_reset'), style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 18)),
          for (final m in metrics) TextField(controller: c[m['code']], keyboardType: TextInputType.number, decoration: InputDecoration(labelText: metricName(m, s.locale))),
          TextField(controller: reason, maxLines: 3, decoration: InputDecoration(labelText: s.t('goals.reset_reason'))),
          const SizedBox(height: 12),
          FilledButton(onPressed: () async {
            await runAction(ctx, s, () => s.api.post('/v1/goals/reset-requests', {
                  'reason': reason.text.trim(),
                  'proposed': {for (final e in c.entries) if (num.tryParse(e.value.text) != null) e.key: num.parse(e.value.text)},
                }), done: s.t('common.saved'));
            if (ctx.mounted) Navigator.pop(ctx);
            await reload();
          }, child: Text(s.t('common.send'))),
        ]),
      ),
    );
  }
}

// ---------------------------------------------------------------- Assessment (A08–A12)

class AssessmentScreen extends StatefulWidget {
  const AssessmentScreen({super.key});
  @override
  State<AssessmentScreen> createState() => _AssessmentScreenState();
}

class _AssessmentScreenState extends State<AssessmentScreen> {
  Map<String, dynamic>? mine;
  Map<String, dynamic> answers = {};
  int index = 0;
  Object? error;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (mine == null) _load();
  }

  Future<void> _load() async {
    final s = AppScope.of(context);
    try {
      final m = Map<String, dynamic>.from(await s.api.get('/v1/assessment?locale=${s.locale}') as Map);
      setState(() {
        mine = m;
        answers = Map<String, dynamic>.from((m['answers'] as Map?) ?? {});
        final flow = _flow();
        final next = flow.indexWhere((q) => !answers.containsKey(q['code']));
        index = next < 0 ? 0 : next;
      });
    } catch (e) {
      setState(() => error = e);
    }
  }

  bool _visible(Map q) {
    final cond = q['condition'] as Map?;
    if (cond == null) return true;
    final a = answers[cond['questionCode']];
    if (a == null || a is List) return false;
    final same = '$a'.toLowerCase() == '${cond['value']}'.toLowerCase();
    return cond['op'] == 'Equals' ? same : !same;
  }

  List<Map> _flow() => ((mine?['questions'] as List?) ?? const []).cast<Map>().where(_visible).toList();

  Future<void> _answer(Map q, Object? v, {bool advance = true}) async {
    final s = AppScope.of(context);
    setState(() => answers[q['code'] as String] = v);
    try {
      await s.api.put('/v1/assessment/attempts/${mine!['attemptId']}/answers/${Uri.encodeComponent(q['code'] as String)}', {'value': v});
      if (advance && mounted) setState(() => index = (index + 1).clamp(0, _flow().length));
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    Widget body;
    if (mine == null) {
      body = error != null ? Center(child: Text(errorText(error!, s))) : const Center(child: CircularProgressIndicator());
    } else if (mine!['assigned'] != true) {
      body = emptyText(s.t('assess.not_assigned'));
    } else if (mine!['status'] == 'Submitted') {
      body = emptyText(s.t('assess.submitted'));
    } else if (mine!['attemptId'] == null) {
      body = Center(child: FilledButton(onPressed: () async {
        await runAction(context, s, () => s.api.post('/v1/assessment/start'));
        mine = null;
        await _load();
      }, child: Text(s.t('assess.start'))));
    } else {
      final flow = _flow();
      if (index >= flow.length) {
        final missing = flow.where((q) => q['required'] == true && (answers[q['code']] == null || answers[q['code']] == '')).toList();
        body = ListView(padding: const EdgeInsets.all(16), children: [
          Text(s.t('assess.review'), style: const TextStyle(fontSize: 20, fontWeight: FontWeight.bold)),
          if (missing.isNotEmpty) ...[
            Text(s.t('assess.missing', {'n': missing.length})),
            for (final q in missing) TextButton(onPressed: () => setState(() => index = flow.indexOf(q)), child: Text(q['text'] as String, textAlign: TextAlign.left)),
          ],
          const SizedBox(height: 12),
          FilledButton(
            onPressed: missing.isNotEmpty ? null : () async {
              await runAction(context, s, () => s.api.post('/v1/assessment/attempts/${mine!['attemptId']}/submit'), done: s.t('assess.submitted'));
              mine = null;
              await _load();
            },
            child: Text(s.t('assess.submit')),
          ),
        ]);
      } else {
        final q = flow[index];
        body = Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            LinearProgressIndicator(value: flow.isEmpty ? 0 : index / flow.length),
            const SizedBox(height: 8),
            Text('${index + 1} / ${flow.length}', style: Theme.of(context).textTheme.bodySmall),
            const SizedBox(height: 8),
            Text(q['text'] as String, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w600)),
            if (q['whyWeAsk'] != null) Text(q['whyWeAsk'] as String, style: Theme.of(context).textTheme.bodySmall),
            const SizedBox(height: 12),
            Expanded(child: _QuestionInput(key: ValueKey(q['code']), q: q, value: answers[q['code']], onAnswer: _answer)),
            Row(children: [
              if (index > 0) TextButton(onPressed: () => setState(() => index--), child: Text(s.t('common.back'))),
              const Spacer(),
              if (q['required'] != true) TextButton(onPressed: () => _answer(q, null), child: Text(s.t('assess.skip'))),
              FilledButton(onPressed: () => setState(() => index++), child: Text(s.t('common.continue'))),
            ]),
          ]),
        );
      }
    }
    return Scaffold(appBar: AppBar(title: Text(s.t('assess.title'))), body: body);
  }
}

class _QuestionInput extends StatefulWidget {
  const _QuestionInput({super.key, required this.q, required this.value, required this.onAnswer});
  final Map q;
  final Object? value;
  final Future<void> Function(Map q, Object? v, {bool advance}) onAnswer;
  @override
  State<_QuestionInput> createState() => _QuestionInputState();
}

class _QuestionInputState extends State<_QuestionInput> {
  late final text = TextEditingController(text: widget.value is String || widget.value is num ? '${widget.value}' : '');
  late List<String> multi = widget.value is List ? (widget.value as List).map((e) => '$e').toList() : <String>[];

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final q = widget.q;
    final type = q['type'] as String;
    final options = ((q['options'] as List?) ?? const []).cast<Map>();
    switch (type) {
      case 'ShortText':
      case 'LongText':
      case 'Numeric':
        return Column(children: [
          TextField(controller: text, maxLines: type == 'LongText' ? 5 : 1, keyboardType: type == 'Numeric' ? TextInputType.number : TextInputType.text),
          const SizedBox(height: 8),
          Align(alignment: Alignment.centerRight, child: OutlinedButton(
            onPressed: () => widget.onAnswer(q, type == 'Numeric' ? num.tryParse(text.text) : text.text.trim()),
            child: Text(s.t('common.save')),
          )),
        ]);
      case 'MultipleChoice':
        return ListView(children: [
          for (final o in options)
            CheckboxListTile(
              value: multi.contains(o['value']),
              title: Text(o['label'] as String),
              onChanged: (v) {
                setState(() => v == true ? multi.add(o['value'] as String) : multi.remove(o['value']));
                widget.onAnswer(q, List<String>.from(multi), advance: false);
              },
            ),
        ]);
      case 'Rating':
        final min = (q['min'] as num?)?.toInt() ?? 1;
        final max = (q['max'] as num?)?.toInt() ?? 5;
        return Wrap(spacing: 8, runSpacing: 8, children: [
          for (var i = min; i <= max; i++) ChoiceChip(label: Text('$i'), selected: '${widget.value}' == '$i', onSelected: (_) => widget.onAnswer(q, i)),
        ]);
      default: // SingleChoice, YesNo, Frequency, Knowledge, Scenario
        final opts = options.isNotEmpty ? options : [{'value': 'yes', 'label': s.t('common.yes')}, {'value': 'no', 'label': s.t('common.no')}];
        return ListView(children: [
          for (final o in opts)
            Card(
              color: '${widget.value}' == '${o['value']}' ? Theme.of(context).colorScheme.primaryContainer : null,
              child: ListTile(title: Text(o['label'] as String), onTap: () => widget.onAnswer(q, o['value'])),
            ),
        ]);
    }
  }
}
