import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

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
        appBar: AppBar(title: const Text('Analiza partija')),
        body: ListenableBuilder(
          listenable: _loader,
          builder: (context, _) {
            if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
            if (_loader.items.isEmpty) return const EmptyView(message: 'Još niste odigrali nijednu partiju.');
            return RefreshIndicator(
              onRefresh: _loader.reload,
              child: ListView(children: [
                for (final g in _loader.items)
                  ListTile(
                    leading: CircleAvatar(
                      backgroundColor: g.outcome == 'Pobjeda' ? Colors.green : g.outcome == 'Poraz' ? Colors.red : Colors.grey,
                      child: Text(g.outcome.substring(0, 1), style: const TextStyle(color: Colors.white)),
                    ),
                    title: Text('vs ${g.opponentName}'),
                    subtitle: Text('${g.myColor} · ${g.timeControlName} · ${Fmt.dateTime(g.startedAt)}\nAnaliza: ${switch (g.analysisStatus) {
                      AnalysisStatus.completed => 'spremna',
                      AnalysisStatus.pending => 'u obradi (Stockfish)',
                      AnalysisStatus.failed => 'nije uspjela',
                      AnalysisStatus.notRequested => 'nije dostupna (prekratka partija)',
                    }}'),
                    isThreeLine: true,
                    trailing: g.ratingChange == null ? null : Text('${g.ratingChange! >= 0 ? '+' : ''}${g.ratingChange}'),
                    onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => GameReviewScreen(gameId: g.id))),
                  ),
                if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: const Text('Učitaj još')),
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
      appBar: AppBar(title: Text('Partija #${widget.gameId}')),
      body: g == null
          ? const LoadingView()
          : ListView(padding: const EdgeInsets.all(16), children: [
              Text('${g.whiteName} vs ${g.blackName} · ${g.result.label}', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 8),
              ChessBoardView(fen: _fens[_ply], whiteBottom: g.blackUserId != me, lastMove: _ply > 0 ? g.moves[_ply - 1] : null),
              Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                IconButton(onPressed: _ply > 0 ? () => setState(() => _ply = 0) : null, icon: const Icon(Icons.first_page)),
                IconButton(onPressed: _ply > 0 ? () => setState(() => _ply--) : null, icon: const Icon(Icons.chevron_left)),
                Text('Potez ${(_ply + 1) ~/ 2} / ${(_fens.length) ~/ 2}'),
                IconButton(onPressed: _ply < _fens.length - 1 ? () => setState(() => _ply++) : null, icon: const Icon(Icons.chevron_right)),
                IconButton(onPressed: _ply < _fens.length - 1 ? () => setState(() => _ply = _fens.length - 1) : null, icon: const Icon(Icons.last_page)),
              ]),
              const SectionTitle('Stockfish analiza (tvoji potezi)'),
              if (_analysis == null)
                Text(g.analysisStatus == AnalysisStatus.pending ? 'Analiza je u obradi u Worker servisu. Osvježite za nekoliko trenutaka.' : 'Analiza nije dostupna za ovu partiju.')
              else ...[
                _bar('Ukupna preciznost', _analysis!.overallAccuracy),
                _bar('Otvaranje', _analysis!.openingAccuracy),
                _bar('Srednja igra', _analysis!.middlegameAccuracy),
                _bar('Završnica', _analysis!.endgameAccuracy),
                _bar('Topovska završnica', _analysis!.rookEndgameAccuracy),
                const SizedBox(height: 8),
                Text('Grube greške – otvaranje: ${_analysis!.openingBlunders}, srednja igra: ${_analysis!.middlegameBlunders}, završnica: ${_analysis!.endgameBlunders}'),
                Text('Greške u vremenskoj oskudici: ${_analysis!.timeTroubleBlunders} · analizirano poteza: ${_analysis!.movesAnalyzed}'),
                const DisabledReason(reason: 'Ovi podaci se koriste kao ulaz u ML model za personalizovane preporuke zagonetki.'),
              ],
              if (g.analysisStatus == AnalysisStatus.pending) TextButton.icon(onPressed: _load, icon: const Icon(Icons.refresh), label: const Text('Osvježi')),
            ]),
    );
  }
}
