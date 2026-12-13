import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../learn/games_history_screen.dart';

class ComputerGameScreen extends StatefulWidget {
  const ComputerGameScreen({super.key, required this.timeControl, required this.level, required this.playAsWhite});

  final TimeControl timeControl;
  final int level;
  final bool playAsWhite;

  @override
  State<ComputerGameScreen> createState() => _ComputerGameScreenState();
}

class _ComputerGameScreenState extends State<ComputerGameScreen> {
  ChessPosition _position = ChessPosition.initial();
  final List<String> _moves = [];
  final List<int> _clocks = [];
  late int _whiteMs = widget.timeControl.baseMinutes * 60000;
  late int _blackMs = widget.timeControl.baseMinutes * 60000;
  DateTime _turnStarted = DateTime.now();
  Timer? _ticker;
  bool _thinking = false;
  bool _over = false;
  String _status = '';

  @override
  void initState() {
    super.initState();
    _ticker = Timer.periodic(const Duration(milliseconds: 250), (_) => _tick());
    if (!widget.playAsWhite) _computerMove();
  }

  @override
  void dispose() {
    _ticker?.cancel();
    super.dispose();
  }

  int _remaining(bool white) {
    final base = white ? _whiteMs : _blackMs;
    final running = !_over && _moves.length >= 2 && _position.whiteToMove == white;
    return running ? base - DateTime.now().difference(_turnStarted).inMilliseconds : base;
  }

  void _tick() {
    if (_over) return;
    setState(() {});
    final side = _position.whiteToMove;
    if (_moves.length >= 2 && _remaining(side) <= 0) {
      _finish(side ? GameResult.blackWins : GameResult.whiteWins, GameEndReason.timeout);
    }
  }

  void _apply(String uci) {
    final move = _position.findMove(uci);
    if (move == null) return;
    final white = _position.whiteToMove;
    if (_moves.length >= 2) {
      final spent = DateTime.now().difference(_turnStarted).inMilliseconds;
      final increment = widget.timeControl.incrementSeconds * 1000;
      if (white) {
        _whiteMs = _whiteMs - spent + increment;
      } else {
        _blackMs = _blackMs - spent + increment;
      }
    }
    setState(() {
      _position = _position.play(move);
      _moves.add(uci);
      _clocks.add((white ? _whiteMs : _blackMs).clamp(0, 1 << 31));
      _turnStarted = DateTime.now();
    });
    final outcome = outcomeOf(_position);
    if (outcome == GameOutcome.checkmate) {
      _finish(white ? GameResult.whiteWins : GameResult.blackWins, GameEndReason.checkmate);
    } else if (outcome != GameOutcome.ongoing) {
      _finish(GameResult.draw, switch (outcome) {
        GameOutcome.stalemate => GameEndReason.stalemate,
        GameOutcome.fiftyMoves => GameEndReason.fiftyMoveRule,
        _ => GameEndReason.insufficientMaterial,
      });
    }
  }

  Future<void> _computerMove() async {
    setState(() => _thinking = true);
    final uci = await compute(computerMoveIsolate, <Object>[_position.fen, widget.level]);
    if (!mounted || _over) return;
    setState(() => _thinking = false);
    if (uci != null) _apply(uci);
  }

  void _onMove(String uci) {
    _apply(uci);
    if (!_over) _computerMove();
  }

  Future<void> _resign() async {
    if (!await confirmAction(context, title: tr('Resign'), message: tr('Resign the game against the computer?'), confirmLabel: tr('Resign'), destructive: true)) return;
    _finish(widget.playAsWhite ? GameResult.blackWins : GameResult.whiteWins, GameEndReason.resignation);
  }

  Future<void> _finish(GameResult result, GameEndReason reason) async {
    if (_over) return;
    _ticker?.cancel();
    setState(() {
      _over = true;
      _status = '${result.label} – ${reason.label}';
    });
    if (_moves.isEmpty) return;
    try {
      final game = Game.fromJson(await context.read<ApiClient>().post('/api/games/computer', {
        'timeControlId': widget.timeControl.id,
        'level': widget.level,
        'playAsWhite': widget.playAsWhite,
        'moves': _moves.join(' '),
        'result': result.name,
        'endReason': reason.name,
        'moveClocksMs': _clocks.join(' '),
      }) as Json);
      if (!mounted) return;
      showSuccess(context, game.analysisStatus == AnalysisStatus.pending ? tr('The game was saved and sent for Stockfish analysis.') : tr('The game was saved.'));
      await showDialog(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(tr('Game over')),
          content: Text(_status),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('Close'))),
            FilledButton(
              onPressed: () {
                Navigator.pop(ctx);
                Navigator.pushReplacement(context, MaterialPageRoute(builder: (_) => GameReviewScreen(gameId: game.id)));
              },
              child: Text(tr('Review game')),
            ),
          ],
        ),
      );
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final myTurn = !_over && !_thinking && _position.whiteToMove == widget.playAsWhite;
    Widget clock(String name, bool white) {
      final active = !_over && _position.whiteToMove == white;
      return ListTile(
        title: Text(name),
        trailing: Container(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
          decoration: BoxDecoration(color: active ? Theme.of(context).colorScheme.primary : Colors.grey.shade300, borderRadius: BorderRadius.circular(8)),
          child: Text(Fmt.clock(_remaining(white)), style: TextStyle(fontSize: 20, fontWeight: FontWeight.bold, color: active ? Colors.white : Colors.black87)),
        ),
      );
    }

    return Scaffold(
      appBar: AppBar(title: Text('${tr('Computer (level {n})', {'n': widget.level})} · ${widget.timeControl.name}')),
      body: ListView(padding: const EdgeInsets.all(12), children: [
        clock(widget.playAsWhite ? tr('Computer') : tr('You'), !widget.playAsWhite),
        ChessBoardView(fen: _position.fen, whiteBottom: widget.playAsWhite, interactive: myTurn, onMove: _onMove, lastMove: _moves.isEmpty ? null : _moves.last),
        clock(widget.playAsWhite ? tr('You') : tr('Computer'), widget.playAsWhite),
        if (_thinking) Center(child: Text(tr('The computer is thinking...'))),
        if (_over) Center(child: Text(_status, style: Theme.of(context).textTheme.titleMedium)),
        const SizedBox(height: 12),
        OutlinedButton.icon(onPressed: _over ? null : _resign, icon: const Icon(Icons.flag), label: Text(tr('Resign'))),
      ]),
    );
  }
}
