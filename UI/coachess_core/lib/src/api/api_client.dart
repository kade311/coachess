import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:http/http.dart' as http;
import 'package:http_parser/http_parser.dart';

import '../i18n/i18n.dart';

class ApiException implements Exception {
  ApiException(this.statusCode, this.message, [Map<String, List<String>>? fieldErrors]) : fieldErrors = fieldErrors ?? const {};

  final int statusCode;
  final String message;
  final Map<String, List<String>> fieldErrors;

  String? field(String name) {
    for (final entry in fieldErrors.entries) {
      if (entry.key.toLowerCase() == name.toLowerCase() || entry.key.toLowerCase().endsWith('.${name.toLowerCase()}')) {
        return entry.value.join(' ');
      }
    }
    return null;
  }

  String get fullMessage => fieldErrors.isEmpty ? message : '$message\n${fieldErrors.values.expand((e) => e).join('\n')}';

  @override
  String toString() => fullMessage;
}

class ApiClient {
  ApiClient(String baseUrl) : baseUrl = baseUrl.endsWith('/') ? baseUrl.substring(0, baseUrl.length - 1) : baseUrl;

  final String baseUrl;
  final http.Client _http = http.Client();
  String? token;
  void Function()? onUnauthorized;

  Map<String, String> get authHeaders => token == null ? {} : {'Authorization': 'Bearer $token'};

  String fileUrl(int id) => '$baseUrl/api/files/$id';

  Uri _uri(String path, [Map<String, dynamic>? query]) {
    final params = <String, String>{};
    query?.forEach((key, value) {
      if (value == null || (value is String && value.trim().isEmpty)) {
        return;
      }
      if (value is DateTime) {
        params[key] = value.toUtc().toIso8601String();
      } else if (value is Enum) {
        params[key] = value.name;
      } else {
        params[key] = value.toString();
      }
    });
    return Uri.parse('$baseUrl$path').replace(queryParameters: params.isEmpty ? null : params);
  }

  Future<dynamic> get(String path, {Map<String, dynamic>? query}) => _send(() => _http.get(_uri(path, query), headers: _headers()));

  Future<dynamic> post(String path, [Object? body]) =>
      _send(() => _http.post(_uri(path), headers: _headers(json: true), body: jsonEncode(body ?? <String, dynamic>{})));

  Future<dynamic> put(String path, [Object? body]) =>
      _send(() => _http.put(_uri(path), headers: _headers(json: true), body: jsonEncode(body ?? <String, dynamic>{})));

  Future<dynamic> delete(String path) => _send(() => _http.delete(_uri(path), headers: _headers()));

  Future<dynamic> upload(String path, List<int> bytes, String fileName, String contentType, Map<String, String> fields) {
    return _send(() async {
      final request = http.MultipartRequest('POST', _uri(path))
        ..headers.addAll(_headers())
        ..fields.addAll(fields)
        ..files.add(http.MultipartFile.fromBytes('file', bytes, filename: fileName, contentType: MediaType.parse(contentType)));
      return http.Response.fromStream(await _http.send(request));
    });
  }

  Future<Uint8List> getBytes(String path, {Map<String, dynamic>? query}) async {
    final response = await _guard(() => _http.get(_uri(path, query), headers: _headers()));
    _ensureSuccess(response);
    return response.bodyBytes;
  }

  Map<String, String> _headers({bool json = false}) => {
        ...authHeaders,
        'Accept': 'application/json',
        'Accept-Language': I18n.instance.code,
        if (json) 'Content-Type': 'application/json; charset=utf-8',
      };

  Future<dynamic> _send(Future<http.Response> Function() call) async {
    final response = await _guard(call);
    _ensureSuccess(response);
    if (response.statusCode == 204 || response.bodyBytes.isEmpty) {
      return null;
    }
    return jsonDecode(utf8.decode(response.bodyBytes));
  }

  Future<http.Response> _guard(Future<http.Response> Function() call) async {
    try {
      return await call().timeout(const Duration(seconds: 30));
    } on SocketException {
      throw ApiException(0, tr('The server is unreachable. Check that the Coachess API is running at {url}.', {'url': baseUrl}));
    } on http.ClientException {
      throw ApiException(0, tr('The connection to the server was interrupted. Please try again.'));
    } on TimeoutException {
      throw ApiException(0, tr('The server is not responding. Please try again in a moment.'));
    }
  }

  void _ensureSuccess(http.Response response) {
    if (response.statusCode >= 200 && response.statusCode < 300) {
      return;
    }
    if (response.statusCode == 401 && token != null) {
      onUnauthorized?.call();
    }
    var message = switch (response.statusCode) {
      401 => tr('Your session has expired or the sign-in details are incorrect.'),
      403 => tr('You do not have permission for this action.'),
      404 => tr('The requested item was not found.'),
      _ => tr('The request failed ({code}).', {'code': response.statusCode})
    };
    final errors = <String, List<String>>{};
    try {
      final body = jsonDecode(utf8.decode(response.bodyBytes));
      if (body is Map<String, dynamic>) {
        if (body['title'] is String && (body['title'] as String).isNotEmpty) {
          message = body['title'] as String;
        }
        final raw = body['errors'];
        if (raw is Map<String, dynamic>) {
          raw.forEach((key, value) => errors[key] = (value as List).map((e) => e.toString()).toList());
        }
      }
    } on FormatException {
      if (response.body.isNotEmpty && response.body.length < 300) {
        message = response.body;
      }
    }
    throw ApiException(response.statusCode, message, errors);
  }
}
