import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:sureshot_mdrt/api.dart';
import 'package:sureshot_mdrt/app_state.dart';
import 'package:sureshot_mdrt/i18n.dart';
import 'package:sureshot_mdrt/screens/programme.dart';
import 'package:sureshot_mdrt/screens/report.dart';

class MemoryStore implements TokenStore {
  String? token;
  @override
  Future<String?> read() async => token;
  @override
  Future<void> write(String? t) async => token = t;
}

http.Response json(Object body, [int status = 200]) => http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});

void main() {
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
    await tester.tap(find.byKey(const Key('plus_meetings')));
    await tester.pump();
    expect(find.text('3'), findsOneWidget);
    await tester.tap(find.text('report.save'));
    await tester.pumpAndSettle();
    expect(sent?['date'], '2026-12-01');
    expect((sent?['values'] as Map)['calls'], 3);
    expect((sent?['values'] as Map)['meetings'], 1);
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
}
