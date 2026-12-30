import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../app_state.dart';
import '../feedback.dart';

/// Academy courses and the AI coach, which answers from the programme's own material and cites it.
class LearnScreen extends StatelessWidget {
  const LearnScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Loader<List<dynamic>>(
      load: () async => await s.api.get('/v1/academy/courses') as List,
      builder: (context, courses, reload) => ListView(padding: const EdgeInsets.all(16), children: [
        if (s.on('ai_coach')) const CoachBox(),
        const SizedBox(height: 12),
        Text(s.t('learn.courses'), style: Theme.of(context).textTheme.titleMedium),
        for (final c in courses.cast<Map>())
          Card(child: ListTile(
            title: Text(c['title'] as String),
            subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              if (c['recommended'] == true) Text(s.t('learn.recommended'), style: TextStyle(color: const Color(0xFF85591D))),
              const SizedBox(height: 4),
              LinearProgressIndicator(value: (c['lessons'] as num) == 0 ? 0 : (c['completed'] as num) / (c['lessons'] as num)),
            ]),
            trailing: Text('${c['completed']}/${c['lessons']}'),
            onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => CourseScreen(id: c['id'] as String))).then((_) => reload()),
          )),
      ]),
    );
  }
}

class CoachBox extends StatefulWidget {
  const CoachBox({super.key});
  @override
  State<CoachBox> createState() => _CoachBoxState();
}

class _CoachBoxState extends State<CoachBox> {
  final q = TextEditingController();
  Map<String, dynamic>? answer;
  bool busy = false, rated = false;

  Future<void> rate(AppState s, bool helpful, [bool wrong = false]) async {
    setState(() => rated = true);
    try {
      await s.api.post('/v1/coach/feedback', {
        'question': q.text.trim(), 'answer': answer!['answer'], 'helpful': helpful, 'wrong': wrong,
        'sources': [for (final x in (answer!['sources'] as List? ?? const [])) (x as Map)['title']],
      });
    } catch (_) {}
  }

  @override
  void dispose() {
    q.dispose();
    super.dispose();
  }

  Future<void> ask(AppState s) async {
    if (q.text.trim().isEmpty) return;
    setState(() { busy = true; rated = false; });
    try {
      answer = Map<String, dynamic>.from(await s.api.post('/v1/coach/ask', {'question': q.text.trim()}) as Map);
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final sources = (answer?['sources'] as List?) ?? const [];
    return Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      Text(s.t('learn.coach'), style: const TextStyle(fontWeight: FontWeight.bold)),
      const SizedBox(height: 8),
      TextField(controller: q, decoration: InputDecoration(hintText: s.t('learn.coach_hint'), suffixIcon: IconButton(icon: const Icon(Icons.send), onPressed: busy ? null : () => ask(s))),
          onSubmitted: (_) => ask(s)),
      if (busy) const Padding(padding: EdgeInsets.only(top: 8), child: LinearProgressIndicator()),
      if (answer != null) ...[
        const SizedBox(height: 8),
        Text(answer!['answer'] as String? ?? ''),
        if (sources.isNotEmpty) Text('${s.t('learn.coach_sources')}: ${sources.map((x) => (x as Map)['title']).join(', ')}', style: Theme.of(context).textTheme.bodySmall),
        if (answer!['found'] == true)
          rated
              ? Text(s.t('coach.thanks'), style: Theme.of(context).textTheme.bodySmall)
              : Wrap(spacing: 4, children: [
                  TextButton.icon(onPressed: () => rate(s, true), icon: const Icon(Icons.thumb_up_outlined, size: 18), label: Text(s.t('coach.helpful'))),
                  TextButton.icon(onPressed: () => rate(s, false), icon: const Icon(Icons.thumb_down_outlined, size: 18), label: Text(s.t('coach.not_helpful'))),
                  TextButton.icon(onPressed: () => rate(s, false, true), icon: const Icon(Icons.report_outlined, size: 18), label: Text(s.t('coach.wrong'))),
                ]),
        if (answer!['found'] == false)
          TextButton(onPressed: () async {
            try {
              await s.api.post('/v1/mentor/queries', {'category': 'other', 'subject': q.text.trim().characters.take(80).toString(), 'body': q.text.trim()});
              if (context.mounted) toast(context, s.t('common.saved'));
            } catch (e) {
              if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
            }
          }, child: Text(s.t('learn.ask_mentor'))),
      ],
    ])));
  }
}

class CourseScreen extends StatelessWidget {
  const CourseScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/academy/courses/$id') as Map),
        builder: (context, d, reload) {
          final course = d['course'] as Map;
          return ListView(padding: const EdgeInsets.all(16), children: [
            Text(course['title'] as String, style: Theme.of(context).textTheme.headlineSmall),
            Text(course['description'] as String? ?? ''),
            const SizedBox(height: 12),
            for (final l in (d['lessons'] as List).cast<Map>())
              ListTile(
                leading: l['completed'] == true ? const Icon(Icons.check_circle, color: Color(0xFF2F7258)) : CircleAvatar(radius: 12, child: Text('${l['order']}', style: const TextStyle(fontSize: 11))),
                title: Text(l['title'] as String),
                subtitle: Text('${l['kind']} · ${l['minutes']} min${l['score'] != null ? ' · ${l['score']}%' : ''}'),
                onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => LessonScreen(id: l['id'] as String))).then((_) => reload()),
              ),
          ]);
        },
      ),
    );
  }
}

class LessonScreen extends StatefulWidget {
  const LessonScreen({super.key, required this.id});
  final String id;
  @override
  State<LessonScreen> createState() => _LessonScreenState();
}

class _LessonScreenState extends State<LessonScreen> {
  final answers = <int, int>{};
  Map<String, dynamic>? result;

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/academy/lessons/${widget.id}') as Map),
        builder: (context, l, reload) {
          final quiz = ((l['quiz'] as List?) ?? const []).cast<Map>();
          final isQuiz = l['kind'] == 'Quiz';
          final next = (result?['nextLessonId'] ?? l['nextLessonId']) as String?;
          final passed = result?['passed'] == true || (l['completed'] == true && !isQuiz);
          return ListView(padding: const EdgeInsets.all(16), children: [
            Text(l['title'] as String, style: Theme.of(context).textTheme.headlineSmall),
            if (l['videoUrl'] != null)
              OutlinedButton.icon(onPressed: () => launchUrl(Uri.parse(l['videoUrl'] as String), mode: LaunchMode.externalApplication), icon: const Icon(Icons.play_arrow), label: const Text('Video')),
            if ((l['body'] as String? ?? '').isNotEmpty) Padding(padding: const EdgeInsets.symmetric(vertical: 8), child: Text(l['body'] as String)),
            if (isQuiz)
              for (var i = 0; i < quiz.length; i++) ...[
                Padding(padding: const EdgeInsets.only(top: 12), child: Text('${i + 1}. ${quiz[i]['question']}', style: const TextStyle(fontWeight: FontWeight.bold))),
                RadioGroup<int>(
                  groupValue: answers[i],
                  onChanged: (v) => setState(() { answers[i] = v!; result = null; }),
                  child: Column(children: [
                    for (var j = 0; j < (quiz[i]['options'] as List).length; j++)
                      RadioListTile<int>(value: j, title: Text((quiz[i]['options'] as List)[j] as String),
                          tileColor: (result?['correctIndexes'] as List?)?.elementAtOrNull(i) == j ? const Color(0xFFE8F2EC) : null),
                  ]),
                ),
              ],
            if (result != null)
              Text(result!['passed'] == true
                  ? (isQuiz ? s.t('lesson.passed', {'score': result!['score']}) : s.t('common.saved'))
                  : s.t('lesson.failed', {'score': result!['score'], 'pass': l['passMark']}),
                  style: TextStyle(color: result!['passed'] == true ? const Color(0xFF2F7258) : const Color(0xFF9C4552), fontWeight: FontWeight.bold)),
            const SizedBox(height: 16),
            if (!passed)
              FilledButton(
                onPressed: isQuiz && answers.length < quiz.length ? null : () async {
                  try {
                    final r = await s.api.post('/v1/academy/lessons/${widget.id}/complete',
                        {'answers': isQuiz ? [for (var i = 0; i < quiz.length; i++) answers[i]] : null});
                    setState(() => result = Map<String, dynamic>.from(r as Map));
                  } catch (e) {
                    if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
                  }
                },
                child: Text(isQuiz ? s.t('lesson.check') : s.t('lesson.done')),
              ),
            if (passed && next != null)
              FilledButton(onPressed: () => Navigator.of(context).pushReplacement(MaterialPageRoute(builder: (_) => LessonScreen(id: next))), child: Text(s.t('lesson.next'))),
            if (passed && next == null) OutlinedButton(onPressed: () => Navigator.of(context).pop(), child: Text(s.t('lesson.back'))),
          ]);
        },
      ),
    );
  }
}
