import 'dart:convert';
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:sureshot_mdrt/api.dart';
import 'package:sureshot_mdrt/app_state.dart';
import 'package:sureshot_mdrt/feedback.dart';
import 'package:sureshot_mdrt/graphics.dart';
import 'package:sureshot_mdrt/i18n.dart';
import 'package:sureshot_mdrt/main.dart';
import 'package:sureshot_mdrt/screens/business.dart';
import 'package:sureshot_mdrt/screens/programme.dart';
import 'package:sureshot_mdrt/screens/notifications.dart';
import 'package:sureshot_mdrt/screens/report.dart';
import 'package:sureshot_mdrt/screens/rewards.dart';

class MemoryStore implements TokenStore {
  String? token;
  @override
  Future<String?> read() async => token;
  @override
  Future<void> write(String? t) async => token = t;
}

http.Response json(Object body, [int status = 200]) => http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});

void main() {
  // There is no speaker in a test run.
  setUpAll(() => Cues.sound = false);
  test('strings fall back to English and fill placeholders', () {
    final s = Strings('hi', {'a': 'नमस्ते {name}'}, {'a': 'Hello {name}', 'b': 'Day {day} of {total}'});
    expect(s.t('a', {'name': 'Ravi'}), 'नमस्ते Ravi');
    expect(s.t('b', {'day': 3, 'total': 365}), 'Day 3 of 365');
    expect(s.t('missing'), 'missing');
    expect(Strings('ur', const {}, const {}).isRtl, isTrue);
  });

  test('a 401 refreshes the token once and repeats the call', () async {
    final store = MemoryStore()..token = 'rt1';
    var calls = 0;
    final api = Api(store: store, baseUrl: 'http://x', client: MockClient((req) async {
      if (req.url.path == '/v1/auth/refresh') return json({'accessToken': 'new', 'refreshToken': 'rt2'});
      calls++;
      return req.headers['authorization'] == 'Bearer new' ? json({'ok': true}) : json({'code': 'auth', 'message': 'Sign in'}, 401);
    }));
    expect(await api.get('/v1/me'), {'ok': true});
    expect(calls, 2);
    expect(store.token, 'rt2');
  });

  test('API errors carry the server message', () async {
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((_) async => json({'code': 'report.late', 'message': 'Too late'}, 422)));
    await expectLater(api.put('/v1/daily/report', {}), throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Too late').having((e) => e.code, 'code', 'report.late')));
  });

  testWidgets('report counters add up and save sends the values', (tester) async {
    Map<String, dynamic>? sent;
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async {
      sent = jsonDecode(req.body) as Map<String, dynamic>;
      return json({});
    }));
    final state = AppState(api)..strings = Strings('en', const {}, const {});
    await tester.pumpWidget(AppScope(state: state, child: MaterialApp(home: Scaffold(body: ReportForm(
      today: const {'today': '2026-12-01', 'reportState': 'due', 'targets': {'calls': 10}, 'today_Values': {'calls': 2}},
      onSaved: () async {},
    )))));
    await tester.tap(find.byKey(const Key('plus_calls')));
    await tester.pump();
    expect(find.text('3'), findsOneWidget);
    // Plus and minus act on their own row, and a number can be typed.
    await tester.enterText(find.byKey(const Key('num_meetings')), '6');
    await tester.pump();
    await tester.tap(find.byKey(const Key('minus_meetings')));
    await tester.pump();
    expect(find.byKey(const Key('premium')), findsNothing);
    expect(state.reportDraft?.values['meetings'], 5);
    await tester.tap(find.text('report.save'));
    await tester.pumpAndSettle();
    expect(state.reportDraft, isNull);
    expect(sent?['date'], '2026-12-01');
    expect((sent?['values'] as Map)['calls'], 3);
    expect((sent?['values'] as Map)['meetings'], 5);
  });

  testWidgets('ticking a daily task saves it for that day', (tester) async {
    final puts = <Map<String, dynamic>>[];
    var done = false;
    Map<String, dynamic> day() => {
          'date': '2026-12-01', 'editable': true, 'reported': false, 'score': done ? 100 : 0, 'earned': done ? 1 : 0, 'possible': 1,
          'tasks': [
            {'id': 't1', 'code': 'plan_day', 'title': 'Plan my day', 'section': 'Morning', 'type': 'Checkbox', 'frequency': 'Daily', 'weight': 1, 'priority': 'Normal',
             'evidenceRequired': false, 'done': done, 'applicable': true},
          ],
        };
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async {
      if (req.method == 'PUT') { puts.add(jsonDecode(req.body) as Map<String, dynamic>); done = true; }
      return json(day());
    }));
    final state = AppState(api)..strings = Strings('en', const {}, const {});
    await tester.pumpWidget(AppScope(state: state, child: const MaterialApp(home: TasksScreen())));
    await tester.pumpAndSettle();
    expect(find.text('Plan my day'), findsOneWidget);
    await tester.tap(find.byType(Checkbox));
    await tester.pumpAndSettle();
    expect(puts.single['tasks'][0], {'taskId': 't1', 'done': true});
    expect(find.text('100%'), findsOneWidget);
  });

  testWidgets('assessment saves an answer and skips questions whose condition is not met', (tester) async {
    final saved = <String, Object?>{};
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async {
      if (req.method == 'PUT') { saved[req.url.pathSegments.last] = (jsonDecode(req.body) as Map)['value']; return json({}); }
      return json({
        'assigned': true, 'attemptId': 'a1', 'status': 'InProgress', 'sections': [], 'answers': {},
        'questions': [
          {'code': 'Q1', 'section': 1, 'type': 'YesNo', 'text': 'Have you sold term plans?', 'required': true, 'sensitive': false, 'options': []},
          {'code': 'Q2', 'section': 1, 'type': 'Numeric', 'text': 'How many last year?', 'required': true, 'sensitive': false, 'options': [],
           'condition': {'questionCode': 'Q1', 'op': 'Equals', 'value': 'yes'}},
          {'code': 'Q3', 'section': 1, 'type': 'ShortText', 'text': 'Your city', 'required': false, 'sensitive': false, 'options': []},
        ],
      });
    }));
    final state = AppState(api)..strings = Strings('en', const {}, const {});
    await tester.pumpWidget(AppScope(state: state, child: const MaterialApp(home: AssessmentScreen())));
    await tester.pumpAndSettle();
    expect(find.text('Have you sold term plans?'), findsOneWidget);
    await tester.tap(find.text('common.no'));
    await tester.pumpAndSettle();
    expect(saved['Q1'], 'no');
    // Q2 only applies after "yes", so the next question is Q3.
    expect(find.text('Your city'), findsOneWidget);
    expect(find.text('1 / 2'), findsNothing);
    expect(find.text('2 / 2'), findsOneWidget);
  });

  test('rupees use Indian grouping and the planner matches the web planner', () {
    expect(rupees(600000), '₹6,00,000');
    expect(rupees(12500000), '₹1,25,00,000');
    expect(rupees(950), '₹950');
    expect(planGoals(1200000, 30000, 0.3, 0.6, 0.5), {'annual_fyp': 1200000, 'annual_policies': 40, 'weekly_presentations': 3, 'weekly_meetings': 5, 'daily_prospects': 2});
  });

  testWidgets('a policy is added from the phone, and a refusal keeps what was typed', (tester) async {
    tester.view.physicalSize = const Size(360 * 2, 760 * 2);
    tester.view.devicePixelRatio = 2;
    addTearDown(tester.view.reset);
    await tester.runAsync(_realFonts);
    final en = (jsonDecode(File('assets/i18n/en.json').readAsStringSync()) as Map).cast<String, String>();
    final posts = <Map>[];
    final policies = <Map>[];
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async {
      if (req.method == 'POST') {
        final b = jsonDecode(req.body) as Map;
        posts.add(b);
        if (posts.length == 1) return json({'code': 'conflict', 'message': 'This policy is already reported.'}, 409);
        policies.add({...b, 'id': '1', 'status': 'Pending'});
        return json(policies.first);
      }
      return req.url.path == '/v1/today' ? json({'progress': {'targetSet': false, 'verified': 26000, 'pending': 0, 'goalPremium': 600000, 'goalPercent': 4}}) : json(policies);
    }));
    final state = AppState(api)..strings = Strings('en', const {}, en);
    await tester.pumpWidget(RepaintBoundary(key: const Key('shot'), child: AppScope(state: state, child: MaterialApp(theme: appTheme('green'), home: const BusinessScreen()))));
    await tester.pumpAndSettle();
    expect(find.text('4%'), findsOneWidget);
    await tester.tap(find.text('Add a policy'));
    await tester.pumpAndSettle();
    FilledButton send() => tester.widget(find.byKey(const Key('biz_send')));
    expect(send().onPressed, isNull);
    for (final (k, v) in [('biz_policy', '512400913'), ('biz_plan', 'Jeevan Anand'), ('biz_premium', '36000'), ('biz_initials', 'RM')]) {
      await tester.enterText(find.byKey(Key(k)), v);
    }
    await tester.pump();
    await tester.tap(find.byKey(const Key('biz_send')));
    await tester.pumpAndSettle();
    expect(find.text('This policy is already reported.'), findsOneWidget);
    await _shot(tester, 'addpolicy');
    await tester.tap(find.byKey(const Key('biz_send')));
    await tester.pumpAndSettle();
    expect(posts.last['firstYearPremium'], 36000);
    expect(posts.last['date'], isoDate(DateTime.now()));
    expect(find.text('Jeevan Anand, RM'), findsOneWidget);
    expect(find.text('₹36,000'), findsOneWidget);
    await _shot(tester, 'business');
  });

  test('no internet at start or in use keeps the person signed in; a refused session signs out', () async {
    var mode = 'offline';
    final store = MemoryStore()..token = 'rt1';
    final api = Api(store: store, baseUrl: 'http://x', client: MockClient((req) async {
      if (mode == 'offline') throw const SocketException('no route');
      if (mode == 'down') return http.Response('<html>', 502);
      if (mode == 'ended') return json({'code': 'auth', 'message': 'Sign in'}, 401);
      return req.url.path == '/v1/auth/refresh' ? json({'accessToken': 'a', 'refreshToken': 'rt1'}) : json({'id': 'u1', 'fullName': 'Priya', 'locale': 'en', 'enabledFeatures': [], 'strings': {}});
    }));
    TestWidgetsFlutterBinding.ensureInitialized();
    final state = AppState(api);
    await state.start();
    expect(state.startError, isA<ApiException>());
    expect(store.token, 'rt1');
    mode = 'down';
    await state.start();
    expect(state.startError, isNotNull);
    expect(store.token, 'rt1');
    mode = 'ok';
    await state.start();
    expect(state.startError, isNull);
    expect(state.me?['fullName'], 'Priya');
    mode = 'ended';
    await expectLater(api.get('/v1/today'), throwsA(isA<ApiException>()));
    expect(state.me, isNull);
    expect(store.token, isNull);
  });

  testWidgets('a report sent without internet waits on the phone and goes out later', (tester) async {
    var online = false;
    final sent = <Map>[];
    final prefs = MemoryPrefs();
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async {
      if (!online) throw const SocketException('no route');
      sent.add(jsonDecode(req.body) as Map);
      return json({});
    }));
    final state = AppState(api, prefs: prefs)..strings = Strings('en', const {}, const {})..me = {'id': 'u1'};
    await tester.pumpWidget(AppScope(state: state, child: MaterialApp(home: Scaffold(body: ReportForm(today: const {'today': '2026-12-01', 'reportState': 'due', 'targets': {}, 'today_Values': {}}, onSaved: () async {})))));
    await tester.tap(find.byKey(const Key('plus_calls')));
    await tester.pump();
    await tester.tap(find.text('report.save'));
    await tester.pumpAndSettle();
    expect(find.text('report.waiting'), findsOneWidget);
    expect(prefs.map['outbox_u1'], contains('2026-12-01'));
    expect((await state.flushReports()).sent, 0);
    online = true;
    expect((await state.flushReports()).sent, 1);
    expect(sent.single['values']['calls'], 1);
    expect(prefs.map.containsKey('outbox_u1'), isFalse);
    expect(state.reportDraft, isNull);
  });

  testWidgets('rewards: a reward is asked for, and a message opens the rewards screen', (tester) async {
    await tester.runAsync(_realFonts);
    tester.view.physicalSize = const Size(360 * 2, 760 * 2);
    tester.view.devicePixelRatio = 2;
    addTearDown(tester.view.reset);
    final en = (jsonDecode(File('assets/i18n/en.json').readAsStringSync()) as Map).cast<String, String>();
    final asked = <String>[];
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async => switch (req.url.path) {
          '/v1/points/redeem' => () { asked.add((jsonDecode(req.body) as Map)['itemId'] as String); return json(_points); }(),
          '/v1/points' => json(_points),
          _ => json({'unread': 1, 'items': [{'id': 'n1', 'kind': 'points', 'title': 'You reached Silver level', 'body': 'Keep going', 'link': '/more/rewards', 'createdAt': '2026-12-25T10:00:00Z', 'read': false}]}),
        }));
    final state = AppState(api)..strings = Strings('en', const {}, en)..me = {'id': 'u1', 'enabledFeatures': ['points']};
    await tester.pumpWidget(RepaintBoundary(key: const Key('shot'), child: AppScope(state: state, child: MaterialApp(theme: appTheme('green'), home: const NotificationsScreen()))));
    await tester.pumpAndSettle();
    await tester.tap(find.text('You reached Silver level'));
    await tester.pumpAndSettle();
    expect(find.byType(RewardsScreen), findsOneWidget);
    expect(find.text('740'), findsOneWidget);
    await _shot(tester, 'rewards');
    await tester.tap(find.text('Get for 150'));
    await tester.pumpAndSettle();
    expect(find.text('This uses 150 points. You will have 590 left.'), findsOneWidget);
    await tester.tap(find.text('Get for 150').last);
    await tester.pumpAndSettle();
    expect(asked, ['s1']);
    for (final (tab, text) in [('This week', 'Rahul Verma'), ('How to earn', 'Finish a lesson'), ('History', 'Helped a teammate')]) {
      await tester.tap(find.text(tab));
      await tester.pumpAndSettle();
      expect(find.text(text), findsOneWidget);
      await _shot(tester, 'rewards_${tab.split(' ').first.toLowerCase()}');
    }
    await tester.pump(const Duration(seconds: 1)); // The last vibration ends.
  });

  testWidgets('home, plan, discipline and more fit a small phone; unsent taps survive a tab change', (tester) async {
    await tester.runAsync(_realFonts);
    tester.view.physicalSize = const Size(360 * 2, 760 * 2);
    tester.view.devicePixelRatio = 2;
    addTearDown(tester.view.reset);
    final en = (jsonDecode(File('assets/i18n/en.json').readAsStringSync()) as Map).cast<String, String>();
    final today = {
      'programmeDay': 13, 'totalDays': 365, 'today': '2026-12-25', 'reportState': 'due', 'deadline': '2026-12-25T20:29:00Z',
      'today_Values': <String, num>{}, 'targets': {'calls': 10, 'prospects': 4, 'meetings': 2, 'presentations': 1}, 'discipline': {'streak': 12, 'score': 86},
      'events': [{'id': 'e1', 'date': '2026-12-25', 'startTime': '18:00:00', 'kind': 'Webinar', 'title': 'Weekly review with Arun Hari', 'joinUrl': 'https://x', 'mandatory': true, 'attended': false}],
      'performance': {'score': 74, 'band': 'amber', 'focus': 'meetings', 'toNextBand': 6, 'parts': [
        for (final (k, p, b) in [('discipline', 86, 'green'), ('tasks', 72, 'amber'), ('meetings', 48, 'red'), ('attendance', 80, 'green'), ('goal', 84, 'green')]) {'key': k, 'percent': p, 'band': b}]},
    };
    final api = Api(store: MemoryStore(), baseUrl: 'http://x', client: MockClient((req) async => switch (req.url.path) {
          '/v1/today' => json(today),
          '/v1/goals' => json({'metrics': [], 'draft': {}, 'defaults': {}, 'current': {'version': 1, 'lockedAt': '2026-12-13T10:00:00Z', 'values': {'annual_fyp': 600000, 'annual_policies': 20, 'weekly_presentations': 6, 'weekly_meetings': 12, 'daily_prospects': 4}}}),
          '/v1/daily/discipline' => json({'score': 71, 'today': 80, 'week': 76, 'month': 72, 'streak': 12, 'onTime': 10, 'late': 1, 'missed': 1, 'earned': 90, 'possible': 120,
            'missedTasks': [for (var i = 0; i < 4; i++) {'code': 'plan', 'title': 'Morning planning', 'date': '2026-12-2$i', 'weight': 1}]}),
          '/v1/points' => json(_points),
          _ => json([]),
        }));
    final state = AppState(api)
      ..strings = Strings('en', const {}, en)
      ..me = {'fullName': 'Priya Sharma', 'cohort': {'programmeDay': 13}, 'enabledFeatures': ['daily_execution', 'business_verification', 'goals', 'academy', 'ai_coach', 'mentorship', 'community', 'groups', 'competitions', 'achievements', 'content_library', 'accountability', 'assessment', 'leave', 'role_play', 'voice_reporting', 'notifications', 'points']}
      ..points = _points;
    await tester.pumpWidget(RepaintBoundary(key: const Key('shot'), child: SureshotApp(state: state..starting = false)));
    await tester.pumpAndSettle();
    expect(find.text('Hi Priya'), findsOneWidget);
    double hidden() => tester.state<ScrollableState>(find.byType(Scrollable).first).position.maxScrollExtent;
    await _shot(tester, 'home0');
    expect(tester.getBottomLeft(find.text('Send report')).dy, lessThan(760 - 64), reason: 'Sending the report must not need a scroll');
    expect(find.byKey(const Key('minus_calls')), findsNothing);
    await tester.tap(find.byKey(const Key('plus_calls')));
    await tester.pumpAndSettle();
    expect(find.text('Not sent yet'), findsOneWidget);
    await _shot(tester, 'home');
    await tester.tap(find.text('My plan'));
    await tester.pumpAndSettle();
    expect(find.text('₹6,00,000'), findsOneWidget);
    await _shot(tester, 'plan');
    await tester.tap(find.text('More'));
    await tester.pumpAndSettle();
    expect(hidden(), lessThan(120));
    await _shot(tester, 'more');
    await tester.tap(find.text('Priya Sharma'));
    await tester.pumpAndSettle();
    expect(find.text('Sign out'), findsOneWidget);
    // Fit to screen can be turned off, and the choice is kept.
    expect(FitToScreen.on.value, isTrue);
    await _shot(tester, 'account');
    await tester.tap(find.byKey(const Key('fit')));
    await tester.pumpAndSettle();
    expect(await state.prefs.read('fit'), 'off');
    await tester.tap(find.byKey(const Key('fit')));
    await tester.pumpAndSettle();
    await tester.pageBack();
    await tester.pumpAndSettle();
    await tester.tap(find.text('My discipline'));
    await tester.pumpAndSettle();
    expect(find.text('4 times'), findsOneWidget);
    await _shot(tester, 'discipline');
    await tester.pageBack();
    await tester.pumpAndSettle();
    await tester.tap(find.text('Home'));
    await tester.pumpAndSettle();
    expect(state.reportDraft?.values['calls'], 1);
    expect(find.text('Not sent yet'), findsOneWidget);
  });
}

const _points = {
  'balance': 740, 'earned': 740, 'thisWeek': 85, 'level': {'code': 'silver', 'from': 600, 'nextCode': 'gold', 'nextFrom': 1500, 'percent': 16},
  'history': [{'id': 'h1', 'kind': 'Bonus', 'points': 25, 'reason': 'Helped a teammate', 'at': '2026-12-25T10:00:00Z'}],
  'rules': [{'code': 'report_on_time', 'points': 10, 'isActive': true}, {'code': 'lesson_done', 'points': 10, 'isActive': true}],
  'league': {'weekStart': '2026-12-21', 'players': 2, 'toNext': 15, 'top': [{'rank': 1, 'name': 'Rahul Verma', 'points': 100, 'me': false}, {'rank': 2, 'name': 'Priya', 'points': 85, 'me': true}], 'mine': {'rank': 2, 'name': 'Priya', 'points': 85, 'me': true}},
  'shop': [{'id': 's1', 'name': 'Shout-out in the community', 'description': 'Your story on the community page for a day.', 'icon': 'megaphone', 'cost': 150}, {'id': 's2', 'name': 'Front-row seat', 'description': 'A reserved seat in the first row.', 'icon': 'trophy', 'cost': 1000}],
};

/// The default test font draws every letter as a wide block, so layouts look taller than on a phone.
bool _fontsLoaded = false;
Future<void> _realFonts() async {
  if (_fontsLoaded) return;
  _fontsLoaded = true;
  final dir = '${Platform.environment['FLUTTER_ROOT']}/bin/cache/artifacts/material_fonts';
  for (final (family, files) in [('RedHatDisplay', ['Display-500', 'Display-700']), ('RedHatText', ['Text-400', 'Text-500', 'Text-600', 'Text-700']), ('Roboto', ['Roboto-Regular.ttf', 'Roboto-Medium.ttf', 'Roboto-Bold.ttf', 'Roboto-Black.ttf']), ('MaterialIcons', ['MaterialIcons-Regular.otf'])]) {
    final loader = FontLoader(family);
    for (final f in files) {
      loader.addFont(File(family.startsWith('RedHat') ? 'assets/fonts/RedHat$f.ttf' : '$dir/$f').readAsBytes().then((b) => ByteData.sublistView(b)));
    }
    await loader.load();
  }
}

/// Saves what is on screen when SHOTS names a folder; does nothing in a normal test run.
Future<void> _shot(WidgetTester tester, String name) async {
  final dir = Platform.environment['SHOTS'];
  if (dir == null) return;
  await tester.runAsync(() async {
    final image = await (tester.renderObject(find.byKey(const Key('shot'))) as RenderRepaintBoundary).toImage(pixelRatio: 1);
    final png = await image.toByteData(format: ui.ImageByteFormat.png);
    File('$dir/$name.png').writeAsBytesSync(png!.buffer.asUint8List());
  });
}
