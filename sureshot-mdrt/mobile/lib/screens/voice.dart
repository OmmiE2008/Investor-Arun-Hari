import 'package:flutter/material.dart';
import 'package:speech_to_text/speech_to_text.dart';

import '../app_state.dart';
import '../feedback.dart';

const voiceCodes = ['calls', 'prospects', 'meetings', 'presentations', 'policies', 'premium', 'followups', 'proposals'];

/// Speak the day's numbers. The phone turns speech into text, the server reads the numbers, and the agent checks them before they are saved.
class VoiceScreen extends StatefulWidget {
  const VoiceScreen({super.key});
  @override
  State<VoiceScreen> createState() => _VoiceScreenState();
}

class _VoiceScreenState extends State<VoiceScreen> {
  final speech = SpeechToText();
  final transcript = TextEditingController();
  bool consent = false, listening = false, busy = false, done = false, micReady = true;
  Map<String, dynamic>? report;
  final values = <String, TextEditingController>{};

  @override
  void dispose() {
    transcript.dispose();
    for (final c in values.values) {
      c.dispose();
    }
    speech.stop();
    super.dispose();
  }

  Future<void> toggle(AppState s) async {
    if (listening) {
      await speech.stop();
      setState(() => listening = false);
      return;
    }
    micReady = await speech.initialize();
    if (!micReady) {
      setState(() {});
      return;
    }
    setState(() => listening = true);
    await speech.listen(
      listenOptions: SpeechListenOptions(partialResults: true, localeId: '${s.locale}_IN'),
      onResult: (r) => setState(() => transcript.text = r.recognizedWords),
    );
  }

  Future<void> read(AppState s) async {
    setState(() => busy = true);
    try {
      final r = Map<String, dynamic>.from(await s.api.post('/v1/me/voice-reports',
          {'consent': consent, 'transcript': transcript.text, 'locale': s.locale, 'transcriptSource': 'device'}) as Map);
      final ex = (r['extracted'] as Map?) ?? const {};
      for (final c in voiceCodes) {
        values[c] = TextEditingController(text: ex[c] == null ? '' : '${ex[c]}');
      }
      setState(() => report = r);
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> confirm(AppState s) async {
    try {
      final v = <String, num>{for (final e in values.entries) if (num.tryParse(e.value.text) != null) e.key: num.parse(e.value.text)};
      await s.api.post('/v1/me/voice-reports/${report!['id']}/confirm', {'values': v, 'note': report!['extractedNote']});
      setState(() => done = true);
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    Widget body;
    if (done) {
      body = Center(child: Text(s.t('voice.done'), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.bold)));
    } else if (report != null) {
      body = ListView(padding: const EdgeInsets.all(16), children: [
        if (report!['notice'] != null) Card(child: Padding(padding: const EdgeInsets.all(12), child: Text(report!['notice'] as String))),
        Text(report!['transcript'] as String? ?? '', style: const TextStyle(fontStyle: FontStyle.italic)),
        const SizedBox(height: 12),
        Text(s.t('voice.check'), style: const TextStyle(fontWeight: FontWeight.bold)),
        for (final c in voiceCodes)
          Padding(padding: const EdgeInsets.only(top: 8), child: TextField(controller: values[c], keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: s.t('act.$c'), border: const OutlineInputBorder(), isDense: true))),
        const SizedBox(height: 16),
        FilledButton(onPressed: () => confirm(s), child: Text(s.t('voice.confirm'))),
        TextButton(onPressed: () async {
          try {
            await s.api.post('/v1/me/voice-reports/${report!['id']}/discard');
          } catch (e) {
        if (context.mounted) toast(context, errorText(e, s), cue: Cue.error);
      }
          setState(() => report = null);
        }, child: Text(s.t('voice.discard'))),
      ]);
    } else {
      body = ListView(padding: const EdgeInsets.all(16), children: [
        Text(s.t('voice.intro')),
        CheckboxListTile(value: consent, onChanged: (v) => setState(() => consent = v ?? false), title: Text(s.t('voice.consent')), controlAffinity: ListTileControlAffinity.leading),
        const SizedBox(height: 8),
        Center(child: FloatingActionButton.large(
          heroTag: 'mic',
          onPressed: consent ? () => toggle(s) : null,
          backgroundColor: listening ? const Color(0xFF9C4552) : bandColor(s.band),
          child: Icon(listening ? Icons.stop : Icons.mic, color: Colors.white),
        )),
        Center(child: Text(listening ? s.t('voice.stop') : s.t('voice.record'))),
        if (!micReady) Text(s.t('voice.no_mic'), style: const TextStyle(color: Color(0xFF9C4552))),
        const SizedBox(height: 12),
        TextField(controller: transcript, maxLines: 4, onChanged: (_) => setState(() {}), decoration: InputDecoration(labelText: s.t('voice.transcript'), border: const OutlineInputBorder())),
        const SizedBox(height: 12),
        FilledButton(onPressed: !consent || busy || transcript.text.trim().isEmpty ? null : () => read(s), child: Text(s.t('voice.read'))),
      ]);
    }
    return Scaffold(appBar: AppBar(title: Text(s.t('more.voice'))), body: SafeArea(child: body));
  }
}
