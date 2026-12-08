import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../learn/games_history_screen.dart';

class OnlineGameScreen extends StatefulWidget {
  const OnlineGameScreen({super.key, required this.gameId});

  final int gameId;

  @override
  State<OnlineGameScreen> createState() => _OnlineGameScreenState();
}

class _OnlineGameScreenState extends State<OnlineGameScreen> {
  Game? _game;
  ChessPosition _position = ChessPosition.initial();
  HubConnection? _hub;
  Timer? _ticker;
  Timer? _fallbackPoll;
  DateTime _loadedAt = DateTime.now();
  bool _sending = false;
  bool _claiming = false;
  bool _resultShown = false;

  ApiClient get _api => context.read<ApiClient>();
  int get _me => context.read<AuthState>().user!.id;
  bool get _iAmWhite => _game?.whiteUserId == _me;

  @override
  void initState() {
    super.initState();
    _load();
    _connect();
    _ticker = Timer.periodic(const Duration(milliseconds: 250), (_) => _tick());
    _fallbackPoll = Timer.periodic(const Duration(seconds: 5), (_) => _load());
  }

  @override
  void dispose() {
    _ticker?.cancel();
    _fallbackPoll?.cancel();
    _hub?.stop();
    super.dispose();
  }

  Future<void> _connect() async {
    try {
      _hub = HubConnectionBuilder()
          .withUrl('${_api.baseUrl}/hubs/game', options: HttpConnectionOptions(accessTokenFactory: () async => _api.token ?? ''))
          .withAutomaticReconnect()
          .build();
      _hub!.on('GameUpdated', (_) => _load());
      await _hub!.start();
      await _hub!.invoke('JoinGame', args: <Object>[widget.gameId]);
    } on Exception catch (e) {
      debugPrint('SignalR connection failed, falling back to polling: $e');
    }
  }

  Future<void> _load() async {
    try {
      final game = Game.fromJson(await _api.get('/api/games/${widget.gameId}') as Json);
      var position = ChessPosition.initial();
      for (final m in game.moves) {
        final move = position.findMove(m);
        if (move == null) break;
        position = position.play(move);
      }
      if (!mounted) return;
      setState(() {
        _game = game;
        _position = position;
        _loadedAt = DateTime.now();
      });
      if (game.status != GameStatus.inProgress) _showResult();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  int _remaining(bool white) {
    final g = _game;
    if (g == null) return 0;
    final base = white ? g.whiteTimeMs : g.blackTimeMs;
    final running = g.status == GameStatus.inProgress && g.moves.length >= 2 && _position.whiteToMove == white && g.lastMoveAt != null;
    if (!running) return base;
    final elapsed = g.serverTime.difference(g.lastMoveAt!).inMilliseconds + DateTime.now().difference(_loadedAt).inMilliseconds;
    return base - elapsed;
  }

  void _tick() {
    if (_game?.status != GameStatus.inProgress) return;
    setState(() {});
    final opponentWhite = !_iAmWhite;
    if (!_claiming && _game!.moves.length >= 2 && _position.whiteToMove == opponentWhite && _remaining(opponentWhite) <= 0) {
      _claimTimeout();
    }
  }

  Future<void> _claimTimeout() async {
    _claiming = true;
    try {
      await _api.post('/api/games/${widget.gameId}/claim-timeout');
      await _load();
    } on ApiException catch (e) {
      debugPrint('Timeout not confirmed yet: ${e.message}');
    } finally {
      _claiming = false;
    }
  }

  Future<void> _move(String uci) async {
    final move = _position.findMove(uci);
    if (move == null || _sending) return;
    final next = _position.play(move);
    final outcome = outcomeOf(next);
    final claimed = switch (outcome) {
      GameOutcome.checkmate => 'checkmate',
      GameOutcome.stalemate => 'stalemate',
      GameOutcome.insufficientMaterial => 'insufficientMaterial',
      _ => 'none',
    };
    setState(() {
      _position = next;
      _sending = true;
    });
    try {
      await _api.post('/api/games/${widget.gameId}/moves', {'move': uci, 'claimedEnd': claimed});
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
      await _load();
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  Future<void> _resign() async {
    if (!await confirmAction(context, title: tr('Resign'), message: tr('Are you sure you want to resign? The game will be lost.'), confirmLabel: tr('Resign'), destructive: true)) return;
    try {
      await _api.post('/api/games/${widget.gameId}/resign');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  void _showResult() {
    if (_resultShown || !mounted) return;
    _resultShown = true;
    _ticker?.cancel();
    _fallbackPoll?.cancel();
    final g = _game!;
    final change = _iAmWhite ? g.whiteRatingChange : g.blackRatingChange;
    final won = (g.result == GameResult.whiteWins && _iAmWhite) || (g.result == GameResult.blackWins && !_iAmWhite);
    showDialog(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(g.result == GameResult.draw ? tr('Draw') : g.result == GameResult.none ? tr('Game aborted') : won ? tr('Victory!') : tr('Loss')),
        content: Text('${g.result.label} · ${g.endReason.label}${change != null ? '\n${tr('Rating change: {c}', {'c': '${change >= 0 ? '+' : ''}$change'})}' : ''}\n\n${tr('The Stockfish analysis of the game will be available under "Game analysis".')}'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('Close'))),
          FilledButton(
            onPressed: () {
              Navigator.pop(ctx);
              Navigator.pushReplacement(context, MaterialPageRoute(builder: (_) => GameReviewScreen(gameId: g.id)));
            },
            child: Text(tr('Review game')),
          ),
        ],
      ),
    );
  }

  Widget _player(String name, int? rating, bool white) {
    final remaining = _remaining(white);
    final active = _game?.status == GameStatus.inProgress && _position.whiteToMove == white;
    return ListTile(
      leading: Icon(Icons.circle, color: white ? Colors.white : Colors.black, shadows: const [Shadow(color: Colors.black, blurRadius: 2)]),
      title: Text(name),
      subtitle: rating == null ? null : Text('ELO $rating'),
      trailing: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(color: active ? Theme.of(context).colorScheme.primary : Colors.grey.shade300, borderRadius: BorderRadius.circular(8)),
        child: Text(Fmt.clock(remaining), style: TextStyle(fontSize: 20, fontWeight: FontWeight.bold, color: active ? Colors.white : Colors.black87)),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final g = _game;
    if (g == null) return Scaffold(appBar: AppBar(title: Text(tr('Game'))), body: const LoadingView());
    final myTurn = g.status == GameStatus.inProgress && _position.whiteToMove == _iAmWhite && !_sending;
    return Scaffold(
      appBar: AppBar(title: Text('${g.timeControlName}${g.isRated ? ' · ${tr('rated')}' : ''}')),
      body: ListView(padding: const EdgeInsets.all(12), children: [
        _iAmWhite ? _player(g.blackName, g.blackRating, false) : _player(g.whiteName, g.whiteRating, true),
        ChessBoardView(fen: _position.fen, whiteBottom: _iAmWhite, interactive: myTurn, onMove: _move, lastMove: g.moves.isEmpty ? null : g.moves.last),
        _iAmWhite ? _player(g.whiteName, g.whiteRating, true) : _player(g.blackName, g.blackRating, false),
        const SizedBox(height: 8),
        Text(g.status == GameStatus.inProgress ? (myTurn ? tr('Your move.') : tr('Waiting for the opponent to move...')) : tr('The game is over: {result}', {'result': g.result.label}), textAlign: TextAlign.center),
        const SizedBox(height: 8),
        Text(g.moves.isEmpty ? tr('No moves yet.') : g.moves.join(' '), style: const TextStyle(fontFamily: 'monospace', fontSize: 12)),
        const SizedBox(height: 12),
        OutlinedButton.icon(
          onPressed: g.status == GameStatus.inProgress ? _resign : null,
          icon: const Icon(Icons.flag),
          label: Text(g.moves.length < 2 ? tr('Abort game') : tr('Resign')),
        ),
      ]),
    );
  }
}
