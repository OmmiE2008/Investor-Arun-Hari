import 'dart:async';
import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

/// An error from the API, with its code and the message to show.
class ApiException implements Exception {
  ApiException(this.status, this.code, this.message, [this.details]);
  final int status;
  final String code;
  final String message;
  final Object? details;

  /// The server could not be reached or did not work: worth trying again, and never a reason to sign out.
  bool get isConnection => status == 0 || status >= 500;
  @override
  String toString() => message;
}

/// Where the refresh token is kept between app launches. The access token lives only in memory.
abstract class TokenStore {
  Future<String?> read();
  Future<void> write(String? token);
}

class SecureTokenStore implements TokenStore {
  static const _key = 'sureshot_refresh_token';
  final _storage = const FlutterSecureStorage();
  @override
  Future<String?> read() => _storage.read(key: _key);
  @override
  Future<void> write(String? token) => token == null ? _storage.delete(key: _key) : _storage.write(key: _key, value: token);
}

/// Talks to the SURESHOT API. Set the server with --dart-define=API_URL=https://api.example.in
class Api {
  Api({http.Client? client, TokenStore? store, String? baseUrl})
      : _client = client ?? http.Client(),
        _store = store ?? SecureTokenStore(),
        baseUrl = baseUrl ?? const String.fromEnvironment('API_URL', defaultValue: 'http://10.0.2.2:5080');

  final http.Client _client;
  final TokenStore _store;
  final String baseUrl;
  String? _access;
  String locale = 'en';
  Future<bool>? _refreshing;

  bool get signedIn => _access != null;

  /// Called when a session that was working has ended, so the app can go to sign-in.
  void Function()? onSignedOut;

  Map<String, String> get _headers => {
        'content-type': 'application/json',
        'accept-language': locale,
        if (_access != null) 'authorization': 'Bearer $_access',
      };

  Future<dynamic> get(String path) => send('GET', path);
  Future<dynamic> post(String path, [Object? body]) => send('POST', path, body);
  Future<dynamic> put(String path, [Object? body]) => send('PUT', path, body);
  Future<dynamic> patch(String path, [Object? body]) => send('PATCH', path, body);

  Future<dynamic> send(String method, String path, [Object? body, bool retry = true]) async {
    final req = http.Request(method, Uri.parse('$baseUrl$path'))..headers.addAll(_headers);
    if (body != null) req.body = jsonEncode(body);
    final http.Response res;
    try {
      res = await http.Response.fromStream(await _client.send(req)).timeout(const Duration(seconds: 60));
    } on Exception {
      throw ApiException(0, 'network', 'No connection. Check your internet and try again.');
    }
    if (res.statusCode == 401 && retry && !path.startsWith('/v1/auth/') && await refresh()) {
      return send(method, path, body, false);
    }
    return _decode(res);
  }

  dynamic _decode(http.Response res) {
    final text = utf8.decode(res.bodyBytes);
    Object? data = text;
    if (text.isEmpty) {
      data = null;
    } else if (res.headers['content-type']?.contains('json') ?? false) {
      try {
        data = jsonDecode(text);
      } on FormatException {
        throw ApiException(502, 'network', 'The server sent an answer that could not be read. Please try again.');
      }
    }
    if (res.statusCode >= 400) {
      final m = data is Map ? data : const {};
      throw ApiException(res.statusCode, (m['code'] ?? 'error') as String, (m['message'] ?? 'Something went wrong.') as String, m['details']);
    }
    return data;
  }

  /// Stores tokens from a session response. Returns the next onboarding step.
  Future<Map<String, dynamic>> _session(Map<String, dynamic> s) async {
    if (s['accessToken'] != null) _access = s['accessToken'] as String;
    if (s['refreshToken'] != null) await _store.write(s['refreshToken'] as String);
    return s;
  }

  Future<Map<String, dynamic>> login(String identifier, String password) async =>
      _session(Map<String, dynamic>.from(await post('/v1/auth/login', {'identifier': identifier, 'password': password, 'locale': locale, 'deviceName': 'Mobile app'}) as Map));

  Future<Map<String, dynamic>> verifyMfa(String mfaToken, String code) async =>
      _session(Map<String, dynamic>.from(await post('/v1/auth/mfa/verify', {'mfaToken': mfaToken, 'code': code, 'deviceName': 'Mobile app'}) as Map));

  /// Uses the stored refresh token for a new access token. Only one refresh runs at a time.
  /// False means the session has ended. A lost connection throws instead, and the person stays signed in.
  Future<bool> refresh() => _refreshing ??= () async {
        try {
          final rt = await _store.read();
          if (rt == null) return false;
          final s = await send('POST', '/v1/auth/refresh', {'refreshToken': rt}, false);
          await _session(Map<String, dynamic>.from(s as Map));
          return true;
        } on ApiException catch (e) {
          if (e.isConnection || e.status == 429) rethrow;
          final had = _access != null;
          _access = null;
          await _store.write(null);
          if (had) onSignedOut?.call();
          return false;
        } finally {
          Future.microtask(() => _refreshing = null);
        }
      }();

  Future<void> logout() async {
    final rt = await _store.read();
    if (rt != null) {
      try {
        await send('POST', '/v1/auth/logout', {'refreshToken': rt}, false);
      } catch (_) {}
    }
    _access = null;
    await _store.write(null);
  }
}
