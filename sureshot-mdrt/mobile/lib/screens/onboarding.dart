import 'package:flutter/material.dart';

import '../app_state.dart';

/// First sign-in steps from the API: replace the temporary password, accept the consents, complete the profile.
/// Staff who must set up an authenticator are sent to the web app.
class OnboardingScreen extends StatefulWidget {
  const OnboardingScreen({super.key});
  @override
  State<OnboardingScreen> createState() => _OnboardingScreenState();
}

class _OnboardingScreenState extends State<OnboardingScreen> {
  final current = TextEditingController();
  final next = TextEditingController();
  final confirm = TextEditingController();
  final city = TextEditingController();
  final agency = TextEditingController();
  final years = TextEditingController();
  List<Map<String, dynamic>>? docs;
  final accepted = <String, bool>{};
  String? error;
  bool busy = false;

  Future<void> run(Future<void> Function() fn) async {
    final s = AppScope.of(context);
    setState(() { busy = true; error = null; });
    try {
      await fn();
      await s.loadMe();
    } catch (e) {
      setState(() => error = errorText(e, s));
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    final step = s.nextStep;
    if (step == 'consent' && docs == null) {
      s.api.get('/v1/consents/current?locale=${s.locale}').then((d) {
        if (mounted) setState(() => docs = (d as List).map((e) => Map<String, dynamic>.from(e as Map)).toList());
      }).catchError((e) {
        if (mounted) setState(() { docs = []; error = errorText(e as Object, s); });
      });
    }
    final children = <Widget>[];
    switch (step) {
      case 'change_password':
        children.addAll([
          Text(s.t('password.title'), style: Theme.of(context).textTheme.headlineSmall),
          Text(s.t('password.rules')),
          TextField(controller: current, obscureText: true, decoration: InputDecoration(labelText: s.t('password.current'))),
          TextField(controller: next, obscureText: true, decoration: InputDecoration(labelText: s.t('password.new'))),
          TextField(controller: confirm, obscureText: true, decoration: InputDecoration(labelText: s.t('password.confirm'))),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: busy ? null : () {
              if (next.text != confirm.text) return setState(() => error = s.t('password.mismatch'));
              run(() async => s.api.post('/v1/auth/password/change', {'currentPassword': current.text, 'newPassword': next.text}));
            },
            child: Text(s.t('common.continue')),
          ),
        ]);
      case 'consent':
        children.add(Text(s.t('consent.title'), style: Theme.of(context).textTheme.headlineSmall));
        if (docs == null) children.add(const Center(child: CircularProgressIndicator()));
        for (final d in docs ?? const <Map<String, dynamic>>[]) {
          final key = d['documentKey'] as String;
          children.add(Card(child: Padding(padding: const EdgeInsets.all(12), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(d['title'] as String, style: const TextStyle(fontWeight: FontWeight.bold)),
            const SizedBox(height: 6),
            Text(d['body'] as String),
            CheckboxListTile(
              contentPadding: EdgeInsets.zero,
              value: accepted[key] ?? false,
              onChanged: (v) => setState(() => accepted[key] = v ?? false),
              title: Text(d['isRequired'] == true ? s.t('consent.accept') : s.t('consent.agree_optional')),
            ),
          ]))));
        }
        children.add(FilledButton(
          onPressed: busy || docs == null || docs!.any((d) => d['isRequired'] == true && accepted[d['documentKey']] != true)
              ? null
              : () => run(() async => s.api.post('/v1/consents', [
                    for (final d in docs!) {'documentKey': d['documentKey'], 'version': d['version'], 'accepted': accepted[d['documentKey']] ?? false}
                  ])),
          child: Text(s.t('consent.submit')),
        ));
      case 'profile':
        children.addAll([
          Text(s.t('profile.title'), style: Theme.of(context).textTheme.headlineSmall),
          Text(s.t('profile.subtitle')),
          TextField(controller: city, decoration: InputDecoration(labelText: s.t('profile.city'))),
          TextField(controller: agency, decoration: InputDecoration(labelText: s.t('profile.agency_code'))),
          TextField(controller: years, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: s.t('profile.years'))),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: busy ? null : () => run(() async => s.api.patch('/v1/me/profile', {
                  'city': city.text.trim(), 'agencyCode': agency.text.trim(), 'yearsAsAgent': int.tryParse(years.text.trim()),
                })),
            child: Text(s.t('profile.submit')),
          ),
        ]);
      default:
        children.add(Text('Finish setting up your account on the SURESHOT website, then sign in again here. ($step)'));
    }
    if (error != null) children.add(Padding(padding: const EdgeInsets.only(top: 12), child: Text(error!, style: TextStyle(color: Theme.of(context).colorScheme.error))));
    children.add(TextButton(onPressed: s.signOut, child: Text(s.t('common.sign_out'))));
    return Scaffold(body: SafeArea(child: ListView(padding: const EdgeInsets.all(24), children: children)));
  }
}
