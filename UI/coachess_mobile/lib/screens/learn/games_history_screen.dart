import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

/// The server sends the outcome as a code (Win, Loss, Draw, InProgress).
String _outcomeLabel(String outcome) => switch (outcome) {
      'Win' => tr('Win'),
      'Loss' => tr('Loss'),
      'Draw' => tr('Draw'),
      _ => tr('In progress'),
    };

class GamesHistoryScreen extends StatefulWidget {
  const GamesHistoryScreen({super.key});

  @override
  State<GamesHistoryScreen> createState() => _GamesHistoryScreenState();
}

class _GamesHistoryScreenState extends State<GamesHistoryScreen> {
  late final PagedLoader<GameListItem> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/games/mine', query: {'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, GameListItem.fromJson);
  });

  @override
  void initState() {
    super.initState();
    _loader.reload();
  }

  @override
  void dispose() {
    _loader.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Game analysis'))),
        body: ListenableBuilder(
          listenable: _loader,
          builder: (context, _) {
            if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
            if (_loader.items.isEmpty) return EmptyView(message: tr('You have not played any games yet.'));
            return RefreshIndicator(
              onRefresh: _loader.reload,
              child: ListView(children: [
                for (final g in _loader.items)
                  ListTile(
                    leading: CircleAvatar(
                      backgroundColor: g.outcome == 'Win' ? Colors.green : g.outcome == 'Loss' ? Colors.red : Colors.grey,
                      child: Text(_outcomeLabel(g.outcome).substring(0, 1), style: const TextStyle(color: Colors.white)),
                    ),
                    title: Text(tr('vs {name}', {'name': g.opponentName})),
                    subtitle: Text('${g.myColor == 'White' ? tr('White') : tr('Black')} · ${_outcomeLabel(g.outcome)} · ${g.timeControlName} · ${Fmt.dateTime(g.startedAt)}\n${tr('Analysis: {status}', {'status': switch (g.analysisStatus) {
                      AnalysisStatus.completed => tr('ready'),
                      AnalysisStatus.pending => tr('in progress (Stockfish)'),
                      AnalysisStatus.failed => tr('failed'),
                      AnalysisStatus.notRequested => tr('not available (game too short)'),
                    }})}'),
                    isThreeLine: true,
                    trailing: g.ratingChange == null ? null : Text('${g.ratingChange! >= 0 ? '+' : ''}${g.ratingChange}'),
                    onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => GameReviewScreen(gameId: g.id))),
                  ),
                if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: Text(tr('Load more'))),
              ]),
            );
          },
        ),
      );
}

class GameReviewScreen extends StatefulWidget {
  const GameReviewScreen({super.key, required this.gameId});

  final int gameId;

  @override
  State<GameReviewScreen> createState() => _GameReviewScreenState();
}

class _GameReviewScreenState extends State<GameReviewScreen> {
  Game? _game;
  GameAnalysis? _analysis;
  List<String> _fens = [ChessPosition.startFen];
  int _ply = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final game = Game.fromJson(await api.get('/api/games/${widget.gameId}') as Json);
      final analysisJson = await api.get('/api/games/${widget.gameId}/analysis');
      var position = ChessPosition.initial();
      final fens = [position.fen];
      for (final m in game.moves) {
        final move = position.findMove(m);
        if (move == null) break;
        position = position.play(move);
        fens.add(position.fen);
      }
      setState(() {
        _game = game;
        _analysis = analysisJson == null ? null : GameAnalysis.fromJson(analysisJson as Json);
        _fens = fens;
        _ply = fens.length - 1;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Widget _bar(String label, double? value) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Row(children: [
          SizedBox(width: 160, child: Text(label)),
          Expanded(child: LinearProgressIndicator(value: value == null ? 0 : value / 100, minHeight: 10, borderRadius: BorderRadius.circular(5))),
          SizedBox(width: 56, child: Text(value == null ? '—' : ' ${value.toStringAsFixed(0)}%')),
        ]),
      );

  @override
  Widget build(BuildContext context) {
    final g = _game;
    final me = context.read<AuthState>().user!.id;
    return Scaffold(
      appBar: AppBar(title: Text(tr('Game #{id}', {'id': widget.gameId}))),
      body: g == null
          ? const LoadingView()
          : ListView(padding: const EdgeInsets.all(16), children: [
              Text('${g.whiteName} vs ${g.blackName} · ${g.result.label}', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 8),
              ChessBoardView(fen: _fens[_ply], whiteBottom: g.blackUserId != me, lastMove: _ply > 0 ? g.moves[_ply - 1] : null),
              Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                IconButton(onPressed: _ply > 0 ? () => setState(() => _ply = 0) : null, icon: const Icon(Icons.first_page)),
                IconButton(onPressed: _ply > 0 ? () => setState(() => _ply--) : null, icon: const Icon(Icons.chevron_left)),
                Text(tr('Move {n} / {total}', {'n': (_ply + 1) ~/ 2, 'total': (_fens.length) ~/ 2})),
                IconButton(onPressed: _ply < _fens.length - 1 ? () => setState(() => _ply++) : null, icon: const Icon(Icons.chevron_right)),
                IconButton(onPressed: _ply < _fens.length - 1 ? () => setState(() => _ply = _fens.length - 1) : null, icon: const Icon(Icons.last_page)),
              ]),
              SectionTitle(tr('Stockfish analysis (your moves)')),
              if (_analysis == null)
                Text(g.analysisStatus == AnalysisStatus.pending ? tr('The Worker service is analysing the game. Refresh in a moment.') : tr('No analysis is available for this game.'))
              else ...[
                _bar(tr('Overall accuracy'), _analysis!.overallAccuracy),
                _bar(tr('Opening'), _analysis!.openingAccuracy),
                _bar(tr('Middlegame'), _analysis!.middlegameAccuracy),
                _bar(tr('Endgame'), _analysis!.endgameAccuracy),
                _bar(tr('Rook endgame'), _analysis!.rookEndgameAccuracy),
                const SizedBox(height: 8),
                Text(tr('Blunders – opening: {o}, middlegame: {m}, endgame: {e}', {'o': _analysis!.openingBlunders, 'm': _analysis!.middlegameBlunders, 'e': _analysis!.endgameBlunders})),
                Text(tr('Time-trouble mistakes: {t} · moves analysed: {n}', {'t': _analysis!.timeTroubleBlunders, 'n': _analysis!.movesAnalyzed})),
                DisabledReason(reason: tr('This data is an input to the ML model for personalised puzzle recommendations.')),
              ],
              if (g.analysisStatus == AnalysisStatus.pending) TextButton.icon(onPressed: _load, icon: const Icon(Icons.refresh), label: Text(tr('Refresh'))),
            ]),
    );
  }
}
