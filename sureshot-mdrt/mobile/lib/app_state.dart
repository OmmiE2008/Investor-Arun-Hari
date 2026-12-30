import 'dart:async';
import 'dart:convert';

import 'package:flutter/material.dart';

import 'api.dart';
import 'feedback.dart';
import 'graphics.dart' show FitToScreen;
import 'i18n.dart';

/// Signed-in person, their language and switched-on modules. Screens read it through [AppScope].
class AppState extends ChangeNotifier {
  AppState(this.api, {Prefs? prefs}) : prefs = prefs ?? MemoryPrefs() {
    api.onSignedOut = () {
      me = null;
      points = null;
      notifyListeners();
    };
  }
  final Api api;
  final Prefs prefs;
  Strings? strings;
  Map<String, dynamic>? me;
  String band = 'green';
  bool starting = true;

  /// Why the app could not open, when the person may well be signed in. Shows "Try again" and not the sign-in screen.
  Object? startError;
  Timer? _again;

  /// Balance and level for the top bar.
  Map<String, dynamic>? points;

  /// The bottom tab that is open, so a message can lead to any of them.
  int tab = 0;
  void openTab(int i) {
    tab = i;
    notifyListeners();
  }

  /// Report taps that have not been sent yet. They survive a tab change and closing the app.
  ({String date, Map<String, num> values})? get reportDraft => _draft;
  ({String date, Map<String, num> values})? _draft;
  set reportDraft(({String date, Map<String, num> values})? d) {
    _draft = d;
    unawaited(prefs.write('draft', d == null ? null : jsonEncode({'user': me?['id'], 'date': d.date, 'values': d.values})).catchError((_) {}));
  }

  /// Reports sent without internet, by date. They go out by themselves later.
  Map<String, Map<String, num>> waiting = {};
  bool _flushing = false;
  String get _outbox => 'outbox_${me?['id']}';

  Future<bool> keepReport(String date, Map<String, num> values) async {
    try {
      final next = {...waiting, date: values};
      await prefs.write(_outbox, jsonEncode(next));
      waiting = next;
      notifyListeners();
      return true;
    } catch (_) {
      return false;
    }
  }

  Future<void> dropReport(String date) async {
    if (waiting.remove(date) == null) return;
    await prefs.write(_outbox, waiting.isEmpty ? null : jsonEncode(waiting));
    notifyListeners();
  }

  /// Sends what is waiting. Returns how many went out and, if the server refused one, why.
  Future<({int sent, Object? refused})> flushReports() async {
    var sent = 0;
    Object? refused;
    if (_flushing || waiting.isEmpty) return (sent: 0, refused: null);
    _flushing = true;
    try {
      for (final e in Map.of(waiting).entries) {
        try {
          await api.put('/v1/daily/report', {'date': e.key, 'values': e.value});
          sent++;
          if (_draft?.date == e.key) reportDraft = null;
        } on ApiException catch (x) {
          if (x.isConnection) break;
          refused = x;
        }
        // Taps sent again while this one was on its way stay in the queue.
        if (identical(waiting[e.key], e.value)) await dropReport(e.key);
      }
    } finally {
      _flushing = false;
    }
    return (sent: sent, refused: refused);
  }

  Future<void> loadPoints() async {
    if (!on('points')) return;
    try {
      points = Map<String, dynamic>.from(await api.get('/v1/points') as Map);
      notifyListeners();
    } catch (_) {
      // The top bar simply keeps the last number.
    }
  }

  String t(String key, [Map<String, Object?> vars = const {}]) => strings?.t(key, vars) ?? key;
  String get locale => api.locale;
  String get nextStep => (me?['nextStep'] as String?) ?? 'complete';
  bool on(String feature) => ((me?['enabledFeatures'] as List?) ?? const []).contains(feature);

  Future<void> start() async {
    _again?.cancel();
    try {
      await Cues.load(prefs);
      FitToScreen.on.value = await prefs.read('fit') != 'off';
      api.locale = await prefs.read('locale') ?? api.locale;
    } catch (_) {}
    strings = await Strings.load(api, api.locale, prefs);
    try {
      if (await api.refresh()) await loadMe();
      startError = null;
    } catch (e) {
      startError = e;
      _again = Timer(const Duration(seconds: 15), start);
    }
    starting = false;
    notifyListeners();
  }

  Future<void> loadMe() async {
    me = Map<String, dynamic>.from(await api.get('/v1/me') as Map);
    final l = me!['locale'] as String? ?? 'en';
    if (l != api.locale) await setLocale(l, save: false);
    try {
      final o = await prefs.read(_outbox);
      waiting = o == null ? {} : {for (final e in (jsonDecode(o) as Map).entries) e.key as String: Map<String, num>.from(e.value as Map)};
      final d = await prefs.read('draft');
      final m = d == null ? null : jsonDecode(d) as Map;
      if (m != null && m['user'] == me!['id']) _draft = (date: m['date'] as String, values: Map<String, num>.from(m['values'] as Map));
    } catch (_) {}
    unawaited(loadPoints());
    notifyListeners();
  }

  Future<void> setLocale(String code, {bool save = true}) async {
    api.locale = code;
    strings = await Strings.load(api, code, prefs);
    unawaited(prefs.write('locale', code).catchError((_) {}));
    if (save && api.signedIn) {
      try {
        await api.put('/v1/me/language', {'locale': code});
      } catch (_) {}
    }
    notifyListeners();
  }

  void setBand(String? b) {
    if (b != null && b != band) {
      band = b;
      notifyListeners();
    }
  }

  Future<void> signOut() async {
    await api.logout();
    me = null;
    points = null;
    waiting = {};
    tab = 0;
    reportDraft = null;
    notifyListeners();
  }
}

class AppScope extends InheritedNotifier<AppState> {
  const AppScope({super.key, required AppState state, required super.child}) : super(notifier: state);
  static AppState of(BuildContext context) => context.dependOnInheritedWidgetOfExactType<AppScope>()!.notifier!;
}

/// Green when on track, orange when average, red when the agent needs attention (the programme's colour theme).
Color bandColor(String band) => switch (band) { 'amber' => const Color(0xFF85591D), 'red' => const Color(0xFF9C4552), _ => const Color(0xFF2F7258) };

/// Shows an API or network error as a short message.
String errorText(Object e, AppState s) => e is! ApiException ? s.t('common.error_generic') : e.status == 0 ? s.t('err.network') : e.status >= 500 ? s.t('err.server') : e.message;

/// Shown in place of a screen that could not load: what happened, and one button that tries again.
class TryAgain extends StatelessWidget {
  const TryAgain({super.key, required this.error, required this.onRetry});
  final Object error;
  final VoidCallback onRetry;
  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Center(child: Padding(padding: const EdgeInsets.all(24), child: Column(mainAxisSize: MainAxisSize.min, children: [
      Icon(Icons.cloud_off_outlined, size: 40, color: Colors.grey.shade600),
      const SizedBox(height: 8),
      Text(s.t('err.not_loaded'), style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
      const SizedBox(height: 4),
      Text(errorText(error, s), textAlign: TextAlign.center),
      const SizedBox(height: 14),
      FilledButton(onPressed: onRetry, style: FilledButton.styleFrom(minimumSize: const Size(160, 48)), child: Text(s.t('err.retry'))),
    ])));
  }
}

/// Loads JSON once and on pull-to-refresh, with loading and error states.
class Loader<T> extends StatefulWidget {
  const Loader({super.key, required this.load, required this.builder});
  final Future<T> Function() load;
  final Widget Function(BuildContext context, T data, Future<void> Function() reload) builder;
  @override
  State<Loader<T>> createState() => _LoaderState<T>();
}

class _LoaderState<T> extends State<Loader<T>> {
  T? data;
  Object? error;

  @override
  void initState() {
    super.initState();
    reload();
  }

  Future<void> reload() async {
    try {
      final d = await widget.load();
      if (mounted) setState(() { data = d; error = null; });
    } catch (e) {
      if (!mounted) return;
      setState(() => error = e);
      // What was already on screen stays there; the person is still told that it is not fresh.
      if (data != null) toast(context, errorText(e, AppScope.of(context)), cue: Cue.error);
    }
  }

  @override
  Widget build(BuildContext context) {
    if (error != null && data == null) {
      return TryAgain(error: error!, onRetry: () { setState(() => error = null); reload(); });
    }
    if (data == null) return const Center(child: CircularProgressIndicator());
    return RefreshIndicator(onRefresh: reload, child: widget.builder(context, data as T, reload));
  }
}

/// A short message at the bottom, with its sound and vibration.
void toast(BuildContext context, String text, {Cue? cue = Cue.success}) {
  if (cue != null) Cues.play(cue);
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(behavior: SnackBarBehavior.floating, content: Text(text)));
}
