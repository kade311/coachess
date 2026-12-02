import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class NotificationsScreen extends StatefulWidget {
  const NotificationsScreen({super.key});

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  PagedResult<AppNotification>? _result;
  bool? _isRead;
  int _page = 1;
  Timer? _timer;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(seconds: 20), (_) => _load());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/notifications', query: {'isRead': _isRead, 'page': _page, 'pageSize': 20});
      if (mounted) setState(() => _result = PagedResult.fromJson(j as Json, AppNotification.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _markRead(AppNotification n) async {
    try {
      await _api.put('/api/notifications/${n.id}/read');
      await _load();
      if (mounted) await context.read<NotificationPoller>().refresh();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _markAll() async {
    try {
      await _api.put('/api/notifications/read-all');
      await _load();
      if (mounted) await context.read<NotificationPoller>().refresh();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.all(16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              SegmentedButton<bool?>(
                segments: const [ButtonSegment(value: null, label: Text('Sve')), ButtonSegment(value: false, label: Text('Nepročitane')), ButtonSegment(value: true, label: Text('Pročitane'))],
                selected: {_isRead},
                onSelectionChanged: (s) {
                  setState(() => _isRead = s.first);
                  _page = 1;
                  _load();
                },
              ),
              const Spacer(),
              OutlinedButton.icon(onPressed: _markAll, icon: const Icon(Icons.done_all), label: const Text('Označi sve kao pročitano')),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema obavještenja.', icon: Icons.notifications_none)
                      : ListView.separated(
                          itemCount: _result!.items.length,
                          separatorBuilder: (_, __) => const Divider(height: 1),
                          itemBuilder: (_, i) {
                            final n = _result!.items[i];
                            return ListTile(
                              leading: Icon(n.isRead ? Icons.mark_email_read_outlined : Icons.mark_email_unread, color: n.isRead ? Colors.grey : Theme.of(context).colorScheme.primary),
                              title: Text(n.title, style: TextStyle(fontWeight: n.isRead ? FontWeight.normal : FontWeight.bold)),
                              subtitle: Text('${n.message}\n${Fmt.dateTime(n.createdAt)}'),
                              isThreeLine: true,
                              trailing: n.isRead ? null : TextButton(onPressed: () => _markRead(n), child: const Text('Označi pročitano')),
                            );
                          },
                        ),
            ),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      );
}
