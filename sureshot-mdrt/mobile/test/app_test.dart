import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:sureshot_mdrt/api.dart';
import 'package:sureshot_mdrt/app_state.dart';
import 'package:sureshot_mdrt/i18n.dart';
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
}
