import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../play/challenge_waiting_sheet.dart';

class FriendsScreen extends StatefulWidget {
  const FriendsScreen({super.key});

  @override
  State<FriendsScreen> createState() => _FriendsScreenState();
}

class _FriendsScreenState extends State<FriendsScreen> {
  List<Friend> _friends = [];
  List<Friend> _requests = [];
  PagedResult<UserLookup>? _found;
  Timer? _debounce;
  Timer? _refresh;
  bool _loading = true;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
    _refresh = Timer.periodic(const Duration(seconds: 30), (_) => _load());
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _refresh?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([
        _api.get('/api/friends', query: {'status': FriendshipStatus.accepted, 'pageSize': 100}),
        _api.get('/api/friends', query: {'status': FriendshipStatus.pending, 'pageSize': 100}),
      ]);
      if (!mounted) return;
      setState(() {
        _friends = PagedResult.fromJson(r[0] as Json, Friend.fromJson).items;
        _requests = PagedResult.fromJson(r[1] as Json, Friend.fromJson).items;
        _loading = false;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _search(String term) async {
    if (term.length < 2) {
      setState(() => _found = null);
      return;
    }
    try {
      final j = await _api.get('/api/friends/find', query: {'search': term, 'pageSize': 20});
      setState(() => _found = PagedResult.fromJson(j as Json, UserLookup.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _call(Future<dynamic> Function() action, String success) async {
    try {
      await action();
      if (mounted) showSuccess(context, success);
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _challenge(PublicUser user) async {
    try {
      final controls = (await _api.get('/api/time-controls/lookup') as List).map((e) => TimeControl.fromJson(e as Json)).toList();
      if (!mounted) return;
      final selected = await showDialog<TimeControl>(
        context: context,
        builder: (ctx) => SimpleDialog(
          title: Text(tr('Challenge {name}', {'name': user.username})),
          children: [for (final t in controls) SimpleDialogOption(onPressed: () => Navigator.pop(ctx, t), child: Text(t.name))],
        ),
      );
      if (selected == null) return;
      final challenge = await _sendChallenge(user, selected);
      if (mounted) await waitForChallenge(context, challenge);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<Challenge> _sendChallenge(PublicUser user, TimeControl timeControl) async {
    try {
      return Challenge.fromJson(await _api.post('/api/challenges', {'challengedUserId': user.id, 'timeControlId': timeControl.id}) as Json);
    } on ApiException catch (e) {
      if (e.statusCode != 409) rethrow;
      // A challenge to this friend is already waiting (e.g. the app was closed), so go back to it.
      final j = await _api.get('/api/challenges', query: {'pageSize': 50});
      final pending = PagedResult.fromJson(j as Json, Challenge.fromJson)
          .items
          .where((c) => !c.isIncoming && c.challenged.id == user.id && c.status == ChallengeStatus.pending)
          .firstOrNull;
      if (pending == null) rethrow;
      return pending;
    }
  }

  Widget _userTile(PublicUser u, {Widget? trailing, String? extra}) => ListTile(
        leading: Stack(children: [
          AuthImage(fileId: u.profileImageId, circle: true, size: 44, fallbackText: u.fullName),
          Positioned(right: 0, bottom: 0, child: Icon(Icons.circle, size: 12, color: u.isOnline ? Colors.green : Colors.grey)),
        ]),
        title: Text('${u.fullName} (${u.username})'),
        subtitle: Text([
          'ELO ${u.rating}',
          u.isOnline ? (u.currentActivity ?? tr('Online')) : tr('Offline'),
          ?extra,
        ].join(' · ')),
        trailing: trailing,
      );

  @override
  Widget build(BuildContext context) {
    final incoming = _requests.where((r) => r.isIncoming).toList();
    final outgoing = _requests.where((r) => !r.isIncoming).toList();
    return DefaultTabController(
      length: 3,
      child: Scaffold(
        appBar: AppBar(
          title: Text(tr('Friends & Social')),
          bottom: TabBar(tabs: [
            Tab(text: tr('Friends')),
            Tab(child: Badge(isLabelVisible: incoming.isNotEmpty, label: Text('${incoming.length}'), child: Text(tr('Requests')))),
            Tab(text: tr('Find')),
          ]),
        ),
        body: TabBarView(children: [
          _loading
              ? const LoadingView()
              : _friends.isEmpty
                  ? EmptyView(message: tr('You have no friends yet. Find players on the "Find" tab.'))
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: ListView(children: [
                        for (final f in _friends)
                          _userTile(f.user, trailing: PopupMenuButton<String>(
                            onSelected: (v) async {
                              if (v == 'challenge') await _challenge(f.user);
                              if (v == 'message' && context.mounted) Navigator.push(context, MaterialPageRoute(builder: (_) => ChatScreen(friend: f.user)));
                              if (v == 'remove' && context.mounted) {
                                if (await confirmAction(context, title: tr('Remove friend'), message: tr('Remove {name} from your friends?', {'name': f.user.username}), confirmLabel: tr('Remove'), destructive: true)) {
                                  await _call(() => _api.delete('/api/friends/${f.friendshipId}'), tr('The friend was removed.'));
                                }
                              }
                            },
                            itemBuilder: (_) => [
                              PopupMenuItem(value: 'challenge', child: ListTile(leading: Icon(Icons.sports_esports), title: Text(tr('Challenge to a game')))),
                              PopupMenuItem(value: 'message', child: ListTile(leading: Icon(Icons.chat_bubble_outline), title: Text(tr('Send a message')))),
                              PopupMenuItem(value: 'remove', child: ListTile(leading: Icon(Icons.person_remove), title: Text(tr('Remove')))),
                            ],
                          )),
                      ]),
                    ),
          ListView(children: [
            SectionTitle(tr('Incoming requests')),
            if (incoming.isEmpty) ListTile(title: Text(tr('No incoming requests.'))),
            for (final r in incoming)
              _userTile(r.user, trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                IconButton(tooltip: tr('Decline'), onPressed: () => _call(() => _api.post('/api/friends/${r.friendshipId}/decline'), tr('The request was declined.')), icon: const Icon(Icons.close, color: Colors.red)),
                IconButton(tooltip: tr('Accept'), onPressed: () => _call(() => _api.post('/api/friends/${r.friendshipId}/accept'), tr('{name} is now your friend.', {'name': r.user.username})), icon: const Icon(Icons.check, color: Colors.green)),
              ])),
            SectionTitle(tr('Sent requests')),
            if (outgoing.isEmpty) ListTile(title: Text(tr('No pending sent requests.'))),
            for (final r in outgoing)
              _userTile(r.user, extra: tr('awaiting a reply'), trailing: TextButton(onPressed: () => _call(() => _api.delete('/api/friends/${r.friendshipId}'), tr('The request was withdrawn.')), child: Text(tr('Withdraw')))),
          ]),
          Column(children: [
            Padding(
              padding: const EdgeInsets.all(12),
              child: TextField(
                decoration: InputDecoration(prefixIcon: Icon(Icons.search), hintText: tr('Username or name (min. 2 characters)')),
                onChanged: (v) {
                  _debounce?.cancel();
                  _debounce = Timer(const Duration(milliseconds: 400), () => _search(v.trim()));
                },
              ),
            ),
            Expanded(
              child: _found == null
                  ? EmptyView(message: tr('Enter a search term to find players.'), icon: Icons.person_search)
                  : _found!.items.isEmpty
                      ? EmptyView(message: tr('No players match the search.'))
                      : ListView(children: [
                          for (final u in _found!.items)
                            _userTile(u.user, trailing: u.canSendRequest
                                ? FilledButton.tonal(
                                    onPressed: () async {
                                      await _call(() => _api.post('/api/friends/requests', {'userId': u.user.id}), tr('The friend request was sent.'));
                                      await _search(u.user.username);
                                    },
                                    child: Text(tr('Add')),
                                  )
                                : Text(u.friendshipStatus?.label ?? '')),
                        ]),
            ),
          ]),
        ]),
      ),
    );
  }
}

class ChatScreen extends StatefulWidget {
  const ChatScreen({super.key, required this.friend});

  final PublicUser friend;

  @override
  State<ChatScreen> createState() => _ChatScreenState();
}

class _ChatScreenState extends State<ChatScreen> {
  final _controller = TextEditingController();
  List<Message> _messages = [];
  Timer? _poll;
  String? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
    _poll = Timer.periodic(const Duration(seconds: 5), (_) => _load());
  }

  @override
  void dispose() {
    _poll?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/messages/${widget.friend.id}', query: {'pageSize': 50});
      if (mounted) setState(() => _messages = PagedResult.fromJson(j as Json, Message.fromJson).items);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _send() async {
    final text = _controller.text.trim();
    if (text.isEmpty) {
      setState(() => _error = tr('The message cannot be empty.'));
      return;
    }
    try {
      await _api.post('/api/messages/${widget.friend.id}', {'content': text});
      _controller.clear();
      setState(() => _error = null);
      await _load();
    } on ApiException catch (e) {
      setState(() => _error = e.fullMessage);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(widget.friend.fullName)),
        body: Column(children: [
          Expanded(
            child: ListView.builder(
              reverse: true,
              padding: const EdgeInsets.all(12),
              itemCount: _messages.length,
              itemBuilder: (_, i) {
                final m = _messages[i];
                return Align(
                  alignment: m.isMine ? Alignment.centerRight : Alignment.centerLeft,
                  child: Container(
                    margin: const EdgeInsets.symmetric(vertical: 4),
                    padding: const EdgeInsets.all(10),
                    constraints: const BoxConstraints(maxWidth: 280),
                    decoration: BoxDecoration(
                      color: m.isMine ? Theme.of(context).colorScheme.primaryContainer : Theme.of(context).colorScheme.surfaceContainerHighest,
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(m.content),
                      Text(Fmt.time(m.sentAt), style: const TextStyle(fontSize: 10)),
                    ]),
                  ),
                );
              },
            ),
          ),
          SafeArea(
            child: Padding(
              padding: const EdgeInsets.all(8),
              child: Row(children: [
                Expanded(child: TextField(controller: _controller, maxLength: 1000, decoration: InputDecoration(hintText: tr('Message...'), errorText: _error, counterText: ''))),
                IconButton(onPressed: _send, icon: const Icon(Icons.send)),
              ]),
            ),
          ),
        ]),
      );
}
