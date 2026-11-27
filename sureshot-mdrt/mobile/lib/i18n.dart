import 'dart:convert';

import 'package:flutter/services.dart';

import 'api.dart';

/// UI strings. English ships in the app; other languages come from the API, which admins edit in Admin > Languages.
class Strings {
  Strings(this.locale, this._map, this._fallback);
  final String locale;
  final Map<String, String> _map;
  final Map<String, String> _fallback;

  static Map<String, String>? _english;

  static Future<Map<String, String>> english() async =>
      _english ??= Map<String, String>.from(jsonDecode(await rootBundle.loadString('assets/i18n/en.json')) as Map);

  static Future<Strings> load(Api api, String locale) async {
    final en = await english();
    try {
      final bundle = await api.get('/v1/i18n/$locale') as Map;
      return Strings(locale, Map<String, String>.from(bundle['strings'] as Map), en);
    } catch (_) {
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
