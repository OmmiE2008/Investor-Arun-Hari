import 'package:audioplayers/audioplayers.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Small things kept on this phone: sound and vibration choices, taps not sent yet, and reports waiting for internet.
abstract class Prefs {
  Future<String?> read(String key);
  Future<void> write(String key, String? value);
}

class PhonePrefs implements Prefs {
  final _storage = const FlutterSecureStorage();
  @override
  Future<String?> read(String key) => _storage.read(key: 'sureshot_$key');
  @override
  Future<void> write(String key, String? value) => value == null ? _storage.delete(key: 'sureshot_$key') : _storage.write(key: 'sureshot_$key', value: value);
}

class MemoryPrefs implements Prefs {
  final map = <String, String>{};
  @override
  Future<String?> read(String key) async => map[key];
  @override
  Future<void> write(String key, String? value) async => value == null ? map.remove(key) : map[key] = value;
}

enum Cue { tap, success, celebrate, error, notify }

/// Short sounds and vibrations, the same set as the web app. Each has its own switch in Settings.
class Cues {
  static bool sound = true;
  static bool vibration = true;
  static final _players = <Cue, AudioPlayer>{};

  static Future<void> load(Prefs p) async {
    sound = await p.read('sound') != 'off';
    vibration = await p.read('vibration') != 'off';
  }

  static void play(Cue c) {
    if (vibration) _vibrate(c);
    if (sound) _sound(c);
  }

  static Future<void> _vibrate(Cue c) async {
    switch (c) {
      case Cue.tap:
        await HapticFeedback.selectionClick();
      case Cue.success || Cue.notify:
        await HapticFeedback.mediumImpact();
      case Cue.error:
        await HapticFeedback.vibrate();
      case Cue.celebrate:
        for (var i = 0; i < 3; i++) {
          await HapticFeedback.heavyImpact();
          await Future<void>.delayed(const Duration(milliseconds: 90));
        }
    }
  }

  static Future<void> _sound(Cue c) async {
    try {
      // Mixes with music and calls instead of stopping them.
      final p = _players[c] ??= AudioPlayer()..setReleaseMode(ReleaseMode.stop);
      await p.stop();
      await p.play(AssetSource('sounds/${c.name}.wav'), volume: c == Cue.tap ? 0.5 : 1,
          ctx: AudioContextConfig(focus: AudioContextConfigFocus.mixWithOthers, respectSilence: true).build());
    } catch (_) {
      // A phone without audio still works.
    }
  }
}
