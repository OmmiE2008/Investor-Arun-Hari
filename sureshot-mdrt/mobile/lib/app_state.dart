import 'package:flutter/material.dart';

import 'api.dart';
import 'i18n.dart';

/// Signed-in person, their language and switched-on modules. Screens read it through [AppScope].
class AppState extends ChangeNotifier {
  AppState(this.api);
  final Api api;
  Strings? strings;
  Map<String, dynamic>? me;
  String band = 'green';
  bool starting = true;

  /// Report taps that have not been sent yet, kept while the agent moves between tabs.
  ({String date, Map<String, num> values})? reportDraft;

  String t(String key, [Map<String, Object?> vars = const {}]) => strings?.t(key, vars) ?? key;
  String get locale => api.locale;
  String get nextStep => (me?['nextStep'] as String?) ?? 'complete';
  bool on(String feature) => ((me?['enabledFeatures'] as List?) ?? const []).contains(feature);

  Future<void> start() async {
    strings = await Strings.load(api, api.locale);
    if (await api.refresh()) await loadMe();
    starting = false;
    notifyListeners();
  }

  Future<void> loadMe() async {
    me = Map<String, dynamic>.from(await api.get('/v1/me') as Map);
    final l = me!['locale'] as String? ?? 'en';
    if (l != api.locale) await setLocale(l, save: false);
    notifyListeners();
  }

  Future<void> setLocale(String code, {bool save = true}) async {
    api.locale = code;
    strings = await Strings.load(api, code);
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
    reportDraft = null;
    notifyListeners();
  }
}

class AppScope extends InheritedNotifier<AppState> {
  const AppScope({super.key, required AppState state, required super.child}) : super(notifier: state);
  static AppState of(BuildContext context) => context.dependOnInheritedWidgetOfExactType<AppScope>()!.notifier!;
}

/// Green when on track, orange when average, red when the agent needs attention (the programme's colour theme).
Color bandColor(String band) => switch (band) { 'amber' => const Color(0xFFAD5C00), 'red' => const Color(0xFFC8102E), _ => const Color(0xFF1D7A3A) };

/// Shows an API or network error as a short message.
String errorText(Object e, AppState s) => e is ApiException ? e.message : s.t('common.error_generic');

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
      if (mounted) setState(() => error = e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    if (error != null && data == null) {
      return Center(child: Padding(padding: const EdgeInsets.all(24), child: Column(mainAxisSize: MainAxisSize.min, children: [
        Text(errorText(error!, s), textAlign: TextAlign.center),
        const SizedBox(height: 12),
        OutlinedButton(onPressed: reload, child: Text(s.t('common.continue'))),
      ])));
    }
    if (data == null) return const Center(child: CircularProgressIndicator());
    return RefreshIndicator(onRefresh: reload, child: widget.builder(context, data as T, reload));
  }
}

void toast(BuildContext context, String text) => ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(text)));
