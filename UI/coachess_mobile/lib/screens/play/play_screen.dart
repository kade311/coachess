import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:signalr_netcore/signalr_client.dart';

import 'computer_game_screen.dart';
import 'online_game_screen.dart';

class PlayScreen extends StatefulWidget {
  const PlayScreen({super.key});

  @override
  State<PlayScreen> createState() => _PlayScreenState();
}

class _PlayScreenState extends State<PlayScreen> {
  List<TimeControl> _timeControls = [];
  TimeControl? _selected;
  List<Challenge> _challenges = [];
  Timer? _timer;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(seconds: 15), (_) => _loadChallenges());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/time-controls/lookup');
      setState(() {
        _timeControls = (j as List).map((e) => TimeControl.fromJson(e as Json)).toList();
        _selected ??= _timeControls.where((t) => t.category == TimeControlCategory.blitz).firstOrNull ?? _timeControls.firstOrNull;
      });
      await _loadChallenges();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _loadChallenges() async {
    try {
      final j = await _api.get('/api/challenges', query: {'pageSize': 10});
      if (mounted) setState(() => _challenges = PagedResult.fromJson(j as Json, Challenge.fromJson).items.where((c) => c.status == ChallengeStatus.pending).toList());
    } on ApiException catch (e) {
      debugPrint('Challenges were not loaded: ${e.message}');
    }
  }

  Future<void> _findOpponent() async {
    final gameId = await showModalBottomSheet<int>(context: context, isDismissible: false, enableDrag: false, builder: (_) => _MatchmakingSheet(timeControl: _selected!));
    if (gameId != null && mounted) {
      await Navigator.push(context, MaterialPageRoute(builder: (_) => OnlineGameScreen(gameId: gameId)));
    }
  }

  Future<void> _playComputer() async {
    var level = 3.0;
    var white = true;
    final start = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => Padding(
          padding: const EdgeInsets.all(20),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Expanded(child: Text(tr('Play against the computer'), style: Theme.of(ctx).textTheme.titleLarge)),
              IconButton(onPressed: () => Navigator.pop(ctx, false), icon: const Icon(Icons.close)),
            ]),
            Text(tr('Difficulty: {n} / 5', {'n': level.round()})),
            Slider(value: level, min: 1, max: 5, divisions: 4, label: '${level.round()}', onChanged: (v) => setLocal(() => level = v)),
            SegmentedButton<bool>(
              segments: [ButtonSegment(value: true, label: Text(tr('White pieces'))), ButtonSegment(value: false, label: Text(tr('Black pieces')))],
              selected: {white},
              onSelectionChanged: (s) => setLocal(() => white = s.first),
            ),
            const SizedBox(height: 16),
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: Text(tr('Start game'))),
          ]),
        ),
      ),
    );
    if (start == true && mounted) {
      await Navigator.push(context, MaterialPageRoute(builder: (_) => ComputerGameScreen(timeControl: _selected!, level: level.round(), playAsWhite: white)));
    }
  }

  Future<void> _respond(Challenge c, bool accept) async {
    try {
      final j = await _api.post('/api/challenges/${c.id}/${accept ? 'accept' : 'decline'}');
      final updated = Challenge.fromJson(j as Json);
      await _loadChallenges();
      if (accept && updated.gameId != null && mounted) {
        await Navigator.push(context, MaterialPageRoute(builder: (_) => OnlineGameScreen(gameId: updated.gameId!)));
      }
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final grouped = <TimeControlCategory, List<TimeControl>>{};
    for (final t in _timeControls) {
      grouped.putIfAbsent(t.category, () => []).add(t);
    }
    return Scaffold(
      appBar: AppBar(title: Text(tr('Play'))),
      body: RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          for (final entry in grouped.entries) ...[
            SectionTitle(entry.key.label),
            Wrap(spacing: 8, runSpacing: 8, children: [
              for (final t in entry.value) ChoiceChip(label: Text(t.name), selected: _selected?.id == t.id, onSelected: (_) => setState(() => _selected = t)),
            ]),
          ],
          const SizedBox(height: 20),
          FilledButton.icon(
            onPressed: _selected == null ? null : _findOpponent,
            icon: const Icon(Icons.search),
            label: Padding(padding: EdgeInsets.all(12), child: Text(tr('Find an opponent'))),
          ),
          if (_selected == null) DisabledReason(reason: tr('Select a time control.')),
          const SizedBox(height: 12),
          OutlinedButton.icon(
            onPressed: _selected == null ? null : _playComputer,
            icon: const Icon(Icons.computer),
            label: Padding(padding: EdgeInsets.all(12), child: Text(tr('Play the computer'))),
          ),
          const SizedBox(height: 12),
          DisabledReason(reason: tr('Challenge friends from More → Friends.')),
          if (_challenges.isNotEmpty) ...[
            SectionTitle(tr('Challenges')),
            for (final c in _challenges)
              Card(
                child: ListTile(
                  leading: Icon(c.isIncoming ? Icons.call_received : Icons.call_made),
                  title: Text(c.isIncoming ? tr('{name} challenges you', {'name': c.challenger.username}) : tr('You challenged {name}', {'name': c.challenged.username})),
                  subtitle: Text('${c.timeControlName} · ${Fmt.time(c.createdAt)}'),
                  trailing: c.isIncoming
                      ? Row(mainAxisSize: MainAxisSize.min, children: [
                          IconButton(tooltip: tr('Decline'), onPressed: () => _respond(c, false), icon: const Icon(Icons.close, color: Colors.red)),
                          IconButton(tooltip: tr('Accept'), onPressed: () => _respond(c, true), icon: const Icon(Icons.check, color: Colors.green)),
                        ])
                      : TextButton(
                          onPressed: () async {
                            try {
                              await _api.post('/api/challenges/${c.id}/cancel');
                              await _loadChallenges();
                            } on ApiException catch (e) {
                              if (context.mounted) showError(context, e);
                            }
                          },
                          child: Text(tr('Cancel|action')),
                        ),
                ),
              ),
          ],
        ]),
      ),
    );
  }
}

class _MatchmakingSheet extends StatefulWidget {
  const _MatchmakingSheet({required this.timeControl});

  final TimeControl timeControl;

  @override
  State<_MatchmakingSheet> createState() => _MatchmakingSheetState();
}

class _MatchmakingSheetState extends State<_MatchmakingSheet> {
  MatchmakingTicket? _ticket;
  Timer? _poll;
  HubConnection? _hub;
  String? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _start();
  }

  @override
  void dispose() {
    _poll?.cancel();
    _hub?.stop();
    super.dispose();
  }

  Future<void> _start() async {
    try {
      _hub = HubConnectionBuilder()
          .withUrl('${_api.baseUrl}/hubs/game', options: HttpConnectionOptions(accessTokenFactory: () async => _api.token ?? ''))
          .withAutomaticReconnect()
          .build();
      _hub!.on('MatchFound', (args) {
        if (args != null && args.isNotEmpty) _matched((args.first as num).toInt());
      });
      await _hub!.start();
    } on Exception catch (e) {
      debugPrint('SignalR is not available, falling back to polling: $e');
    }
    try {
      final ticket = MatchmakingTicket.fromJson(await _api.post('/api/matchmaking', {'timeControlId': widget.timeControl.id}) as Json);
      setState(() => _ticket = ticket);
      if (ticket.gameId != null) {
        _matched(ticket.gameId!);
        return;
      }
      _poll = Timer.periodic(const Duration(seconds: 2), (_) => _refresh());
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    }
  }

  Future<void> _refresh() async {
    final ticket = _ticket;
    if (ticket == null) return;
    try {
      final updated = MatchmakingTicket.fromJson(await _api.get('/api/matchmaking/${ticket.id}') as Json);
      if (!mounted) return;
      setState(() => _ticket = updated);
      if (updated.gameId != null) _matched(updated.gameId!);
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    }
  }

  void _matched(int gameId) {
    _poll?.cancel();
    if (mounted && ModalRoute.of(context)?.isCurrent == true) Navigator.pop(context, gameId);
  }

  Future<void> _cancel() async {
    _poll?.cancel();
    final ticket = _ticket;
    if (ticket != null) {
      try {
        await _api.post('/api/matchmaking/${ticket.id}/cancel');
      } on ApiException catch (e) {
        if (e.statusCode == 400) {
          await _refresh();
          return;
        }
      }
    }
    if (mounted) Navigator.pop(context);
  }

  @override
  Widget build(BuildContext context) => PopScope(
        canPop: false,
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Text(tr('Looking for an opponent'), style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 16),
            if (_error != null) Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error)) else const CircularProgressIndicator(),
            const SizedBox(height: 16),
            Text(tr('Time control: {name}', {'name': widget.timeControl.name})),
            if (_ticket != null) ...[
              Text(tr('Target ELO range: {min} – {max}', {'min': _ticket!.ratingRangeMin, 'max': _ticket!.ratingRangeMax})),
              Text(tr('Waiting: {t}', {'t': Fmt.clock(_ticket!.waitingSeconds * 1000)})),
            ],
            const SizedBox(height: 16),
            OutlinedButton(onPressed: _cancel, child: Text(_error != null ? tr('Close') : tr('Cancel search'))),
          ]),
        ),
      );
}
