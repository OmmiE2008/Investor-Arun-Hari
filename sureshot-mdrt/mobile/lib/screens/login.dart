import 'package:flutter/material.dart';

import '../app_state.dart';

/// Sign in with the mobile number, email or ID and the password an admin issued.
class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});
  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final id = TextEditingController();
  final pw = TextEditingController();
  final code = TextEditingController();
  String? mfaToken;
  String? error;
  bool busy = false;
  List<Map<String, dynamic>> languages = [];

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (languages.isEmpty) {
      AppScope.of(context).api.get('/v1/languages').then((l) {
        if (mounted) setState(() => languages = (l as List).map((e) => Map<String, dynamic>.from(e as Map)).toList());
      }).catchError((_) {});
    }
  }

  Future<void> submit() async {
    final s = AppScope.of(context);
    setState(() { busy = true; error = null; });
    try {
      final res = mfaToken == null ? await s.api.login(id.text.trim(), pw.text) : await s.api.verifyMfa(mfaToken!, code.text.trim());
      if (res['status'] == 'mfa_required') {
        setState(() => mfaToken = res['mfaToken'] as String?);
      } else {
        await s.loadMe();
      }
    } catch (e) {
      setState(() => error = errorText(e, s));
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      body: SafeArea(
        child: ListView(padding: const EdgeInsets.all(24), children: [
          const SizedBox(height: 32),
          Text('SURESHOT MDRT', style: Theme.of(context).textTheme.headlineMedium?.copyWith(fontWeight: FontWeight.w800)),
          const SizedBox(height: 8),
          Text(s.t('login.title'), style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 24),
          if (languages.isNotEmpty)
            DropdownButtonFormField<String>(
              initialValue: languages.any((l) => l['code'] == s.locale) ? s.locale : null,
              decoration: InputDecoration(labelText: s.t('more.language')),
              items: [for (final l in languages) DropdownMenuItem(value: l['code'] as String, child: Text(l['nativeName'] as String))],
              onChanged: (v) => v == null ? null : s.setLocale(v, save: false),
            ),
          const SizedBox(height: 12),
          if (mfaToken == null) ...[
            TextField(controller: id, decoration: InputDecoration(labelText: s.t('login.identifier')), keyboardType: TextInputType.emailAddress, autocorrect: false),
            const SizedBox(height: 12),
            TextField(controller: pw, decoration: InputDecoration(labelText: s.t('login.password')), obscureText: true, onSubmitted: (_) => submit()),
          ] else
            TextField(controller: code, decoration: InputDecoration(labelText: s.t('mfa.code')), keyboardType: TextInputType.number, onSubmitted: (_) => submit()),
          if (error != null) Padding(padding: const EdgeInsets.only(top: 12), child: Text(error!, style: TextStyle(color: Theme.of(context).colorScheme.error))),
          const SizedBox(height: 24),
          FilledButton(style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)), onPressed: busy ? null : submit, child: Text(s.t('login.submit'))),
        ]),
      ),
    );
  }
}
