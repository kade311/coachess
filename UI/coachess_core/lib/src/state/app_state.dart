import 'dart:async';

import 'package:flutter/foundation.dart';

import '../api/api_client.dart';
import '../i18n/i18n.dart';
import '../models/models.dart';

class AuthState extends ChangeNotifier {
  AuthState(this.api) {
    api.onUnauthorized = _expire;
  }

  final ApiClient api;
  UserDto? _user;
  String? sessionMessage;

  UserDto? get user => _user;
  bool get isLoggedIn => _user != null;

  Future<void> login(String username, String password, {String? requiredRole}) async {
    final response = AuthResponse.fromJson(await api.post('/api/auth/login', {'username': username, 'password': password}) as Json);
    api.token = response.token;
    if (requiredRole != null && !response.user.roles.contains(requiredRole)) {
      await _serverLogout();
      throw ApiException(403, tr('This account cannot use this application (required role: {role}).', {'role': requiredRole}));
    }
    _user = response.user;
    sessionMessage = null;
    notifyListeners();
  }

  Future<void> register(Map<String, dynamic> request) async {
    final response = AuthResponse.fromJson(await api.post('/api/auth/register', request) as Json);
    api.token = response.token;
    _user = response.user;
    notifyListeners();
  }

  Future<void> refreshUser() async {
    _user = UserDto.fromJson(await api.get('/api/users/me') as Json);
    notifyListeners();
  }

  void updateUser(UserDto user) {
    _user = user;
    notifyListeners();
  }

  Future<void> logout() async {
    await _serverLogout();
    _user = null;
    notifyListeners();
  }

  Future<void> _serverLogout() async {
    try {
      await api.post('/api/auth/logout');
    } on ApiException catch (e) {
      debugPrint('Server logout failed: ${e.message}');
    } finally {
      api.token = null;
    }
  }

  void _expire() {
    api.token = null;
    if (_user != null) {
      _user = null;
      sessionMessage = tr('Your session has expired. Please sign in again.');
      notifyListeners();
    }
  }
}

class NotificationPoller extends ChangeNotifier {
  NotificationPoller(this.api);

  final ApiClient api;
  Timer? _timer;
  int unread = 0;

  void start() {
    _timer?.cancel();
    refresh();
    _timer = Timer.periodic(const Duration(seconds: 20), (_) => refresh());
  }

  void stop() {
    _timer?.cancel();
    _timer = null;
    unread = 0;
  }

  Future<void> refresh() async {
    if (api.token == null) {
      return;
    }
    try {
      final result = await api.get('/api/notifications/unread-count') as Json;
      final count = (result['count'] as num).toInt();
      if (count != unread) {
        unread = count;
        notifyListeners();
      }
    } on ApiException {
      return;
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }
}

class PagedLoader<T> extends ChangeNotifier {
  PagedLoader(this._fetch, {this.pageSize = 20});

  final Future<PagedResult<T>> Function(int page, int pageSize) _fetch;
  final int pageSize;
  final List<T> items = [];
  int _page = 0;
  int total = 0;
  bool loading = false;
  ApiException? error;

  bool get hasMore => items.length < total;

  Future<void> reload() async {
    items.clear();
    _page = 0;
    total = 0;
    await loadMore(force: true);
  }

  Future<void> loadMore({bool force = false}) async {
    if (loading || (!force && !hasMore)) {
      return;
    }
    loading = true;
    error = null;
    notifyListeners();
    try {
      final result = await _fetch(_page + 1, pageSize);
      _page++;
      total = result.totalCount;
      items.addAll(result.items);
    } on ApiException catch (e) {
      error = e;
    } finally {
      loading = false;
      notifyListeners();
    }
  }
}
