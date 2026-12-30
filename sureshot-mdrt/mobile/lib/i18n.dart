import 'dart:convert';

import 'package:flutter/services.dart';

import 'api.dart';
import 'feedback.dart';

/// UI strings. English ships in the app; other languages come from the API, which admins edit in Admin > Languages.
class Strings {
  Strings(this.locale, this._map, this._fallback);
  final String locale;
  final Map<String, String> _map;
  final Map<String, String> _fallback;

  static Map<String, String>? _english;

  static Future<Map<String, String>> english() async =>
      _english ??= Map<String, String>.from(jsonDecode(await rootBundle.loadString('assets/i18n/en.json')) as Map);

  static Future<Strings> load(Api api, String locale, [Prefs? prefs]) async {
    final en = await english();
    try {
      final bundle = await api.get('/v1/i18n/$locale') as Map;
      final map = Map<String, String>.from(bundle['strings'] as Map);
      if (locale != 'en') await prefs?.write('strings_$locale', jsonEncode(map));
      return Strings(locale, map, en);
    } catch (_) {
      // Without internet the last words downloaded in this language are used, so the app does not jump to English.
      try {
        final kept = await prefs?.read('strings_$locale');
        if (kept != null) return Strings(locale, Map<String, String>.from(jsonDecode(kept) as Map), en);
      } catch (_) {}
      return Strings(locale, const {}, en);
    }
  }

  /// Looks a key up, then English, then shows the key. {name} placeholders are filled from [vars].
  String t(String key, [Map<String, Object?> vars = const {}]) {
    var s = _map[key] ?? _fallback[key] ?? key;
    vars.forEach((k, v) => s = s.replaceAll('{$k}', '$v'));
    return s;
  }

  static const rightToLeft = {'ur'};
  bool get isRtl => rightToLeft.contains(locale);
}
