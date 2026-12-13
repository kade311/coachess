import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:signalr_netcore/signalr_client.dart';

import 'online_game_screen.dart';

/// Blocks the app until the challenged friend answers or the challenge is cancelled.
/// Opens the game as soon as the friend accepts.
Future<void> waitForChallenge(BuildContext context, Challenge challenge) async {
  final gameId = await showModalBottomSheet<int>(
    context: context,
    isDismissible: false,
    enableDrag: false,
    builder: (_) => _ChallengeWaitingSheet(challenge: challenge),
  );
  if (gameId != null && context.mounted) {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => OnlineGameScreen(gameId: gameId)));
  }
}

class _ChallengeWaitingSheet extends StatefulWidget {
  const _ChallengeWaitingSheet({required this.challenge});

  final Challenge challenge;

  @override
  State<_ChallengeWaitingSheet> createState() => _ChallengeWaitingSheetState();
}

class _ChallengeWaitingSheetState extends State<_ChallengeWaitingSheet> {
  final Stopwatch _waiting = Stopwatch()..start();
  Timer? _clock;
  Timer? _poll;
  HubConnection? _hub;
  String? _error;
  String? _closedReason;
  bool _refreshing = false;
  bool _cancelling = false;
  bool _done = false;

  ApiClient get _api => context.read<ApiClient>();

  String get _opponent => widget.challenge.challenged.username;

  @override
  void initState() {
    super.initState();
    _clock = Timer.periodic(const Duration(seconds: 1), (_) => setState(() {}));
    _poll = Timer.periodic(const Duration(seconds: 2), (_) => _refresh());
    _listen();
  }

  @override
  void dispose() {
    _stopTimers();
    _hub?.stop();
    super.dispose();
  }

  void _stopTimers() {
    _clock?.cancel();
    _poll?.cancel();
    _waiting.stop();
  }

  Future<void> _listen() async {
    final api = _api;
    try {
      final hub = HubConnectionBuilder()
          .withUrl('${api.baseUrl}/hubs/game', options: HttpConnectionOptions(accessTokenFactory: () async => api.token ?? ''))
          .withAutomaticReconnect()
          .build();
      _hub = hub;
      // The signal only triggers a refresh: the game must belong to this challenge.
      hub.on('MatchFound', (_) => _refresh());
      await hub.start();
      if (!mounted) await hub.stop();
    } on Exception catch (e) {
      debugPrint('SignalR is not available, falling back to polling: $e');
    }
  }

  Future<void> _refresh() async {
    if (!mounted || _done || _refreshing) return;
    _refreshing = true;
    try {
      final j = await _api.get('/api/challenges', query: {'pageSize': 50});
      if (!mounted || _done) return;
      final current = PagedResult.fromJson(j as Json, Challenge.fromJson).items.where((c) => c.id == widget.challenge.id).firstOrNull;
      if (current?.gameId != null) {
        _close(current!.gameId);
        return;
      }
      setState(() => _error = null);
      // An expired challenge is no longer returned by the server.
      if (current == null) {
        _finish(tr('The challenge has expired.'));
      } else if (current.status == ChallengeStatus.declined) {
        _finish(tr('{name} declined the challenge.', {'name': _opponent}));
      } else if (current.status == ChallengeStatus.cancelled) {
        _finish(tr('The challenge was cancelled.'));
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      _refreshing = false;
    }
  }

  void _finish(String reason) {
    _stopTimers();
    setState(() => _closedReason = reason);
  }

  void _close([int? gameId]) {
    if (_done || !mounted) return;
    _done = true;
    _stopTimers();
    Navigator.pop(context, gameId);
  }

  Future<void> _cancel() async {
    setState(() => _cancelling = true);
    try {
      await _api.post('/api/challenges/${widget.challenge.id}/cancel');
      _close();
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _cancelling = false;
        _error = e.message;
      });
      // The friend may have answered at the same moment, so check what happened.
      if (e.statusCode == 400) await _refresh();
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final closed = _closedReason != null;
    return PopScope(
      canPop: false,
      child: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: SizedBox(
            width: double.infinity,
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(
                _closedReason ?? tr('Waiting for {name} to accept', {'name': _opponent}),
                style: theme.textTheme.titleLarge,
                textAlign: TextAlign.center,
              ),
              const SizedBox(height: 16),
              if (!closed) ...[
                Text(Fmt.clock(_waiting.elapsedMilliseconds), style: theme.textTheme.displaySmall),
                const SizedBox(height: 16),
                const LinearProgressIndicator(),
                const SizedBox(height: 16),
              ],
              Text(tr('Time control: {name}', {'name': widget.challenge.timeControlName})),
              if (_error != null && !closed) ...[
                const SizedBox(height: 8),
                Text(_error!, textAlign: TextAlign.center, style: TextStyle(color: theme.colorScheme.error)),
              ],
              const SizedBox(height: 16),
              if (closed)
                FilledButton(onPressed: _close, child: Text(tr('Close')))
              else
                OutlinedButton(onPressed: _cancelling ? null : _cancel, child: Text(tr('Cancel challenge'))),
            ]),
          ),
        ),
      ),
    );
  }
}
