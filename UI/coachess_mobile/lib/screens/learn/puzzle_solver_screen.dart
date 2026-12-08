import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class PuzzleSolverScreen extends StatefulWidget {
  const PuzzleSolverScreen({super.key, required this.puzzles, required this.mode, this.recommendationLogId});

  final List<Puzzle> puzzles;
  final PuzzleMode mode;
  final int? recommendationLogId;

  @override
  State<PuzzleSolverScreen> createState() => _PuzzleSolverScreenState();
}

class _PuzzleSolverScreenState extends State<PuzzleSolverScreen> {
  static const _rushSeconds = 180;
  static const _survivalLives = 3;

  int _index = 0;
  late ChessPosition _position;
  int _step = 0;
  int _mistakes = 0;
  String? _lastMove;
  bool _finished = false;
  bool _solved = false;
  String _feedback = '';
  DateTime _startedAt = DateTime.now();
  PuzzleAttemptResult? _result;
  int _score = 0;
  int _lives = _survivalLives;
  int _remainingSeconds = _rushSeconds;
  Timer? _timer;
  bool _sessionOver = false;

  Puzzle get _puzzle => widget.puzzles[_index];
  bool get _timedMode => widget.mode == PuzzleMode.rush || widget.mode == PuzzleMode.survival;
  bool get _playerIsWhite => _puzzle.fen.split(' ')[1] == 'w';

  @override
  void initState() {
    super.initState();
    _loadPuzzle();
    if (widget.mode == PuzzleMode.rush) {
      _timer = Timer.periodic(const Duration(seconds: 1), (_) {
        setState(() => _remainingSeconds--);
        if (_remainingSeconds <= 0) _endSession();
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  void _loadPuzzle() {
    _position = ChessPosition.fromFen(_puzzle.fen);
    _step = 0;
    _mistakes = 0;
    _lastMove = null;
    _finished = false;
    _solved = false;
    _result = null;
    _feedback = _puzzle.goal;
    _startedAt = DateTime.now();
  }

  void _onMove(String uci) {
    if (_finished || _sessionOver) return;
    final expected = _puzzle.solutionMoves[_step];
    final move = _position.findMove(uci);
    if (move == null) return;
    final next = _position.play(move);
    final expectedMove = _position.findMove(expected);
    final alternativeMate = next.isCheckmate && expectedMove != null && _position.play(expectedMove).isCheckmate;
    if (uci == expected || alternativeMate) {
      setState(() {
        _position = next;
        _lastMove = uci;
        _step++;
        _feedback = tr('Correct!');
      });
      if (_step >= _puzzle.solutionMoves.length || alternativeMate) {
        _complete(true);
        return;
      }
      Future.delayed(const Duration(milliseconds: 450), () {
        if (!mounted || _finished) return;
        final reply = _position.findMove(_puzzle.solutionMoves[_step]);
        if (reply == null) return;
        setState(() {
          _position = _position.play(reply);
          _lastMove = _puzzle.solutionMoves[_step];
          _step++;
          _feedback = tr('Your opponent moved. Continue.');
        });
      });
    } else {
      setState(() {
        _mistakes++;
        _feedback = tr('Wrong – try again.');
      });
      if (_timedMode || _mistakes >= 3) {
        _complete(false);
      }
    }
  }

  Future<void> _complete(bool solved) async {
    setState(() {
      _finished = true;
      _solved = solved;
      _feedback = solved ? tr('Puzzle solved!') : tr('Puzzle not solved.');
      if (solved) _score++;
      if (!solved && widget.mode == PuzzleMode.survival) _lives--;
    });
    try {
      final j = await context.read<ApiClient>().post('/api/puzzles/${_puzzle.id}/attempts', {
        'solved': solved,
        'timeSpentSeconds': DateTime.now().difference(_startedAt).inSeconds.clamp(1, 3600),
        'mistakesCount': _mistakes,
        'mode': widget.mode.name,
        'recommendationLogId': widget.recommendationLogId,
      });
      if (mounted) setState(() => _result = PuzzleAttemptResult.fromJson(j as Json));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
      if (e.statusCode == 403) _endSession();
    }
    if (widget.mode == PuzzleMode.survival && _lives <= 0) {
      _endSession();
    } else if (_timedMode && !_sessionOver) {
      Future.delayed(const Duration(milliseconds: 700), _next);
    }
  }

  void _next() {
    if (!mounted || _sessionOver) return;
    if (_index + 1 >= widget.puzzles.length) {
      _endSession();
      return;
    }
    setState(() {
      _index++;
      _loadPuzzle();
    });
  }

  void _showSolution() {
    var position = ChessPosition.fromFen(_puzzle.fen);
    for (final m in _puzzle.solutionMoves) {
      final move = position.findMove(m);
      if (move == null) break;
      position = position.play(move);
    }
    setState(() {
      _position = position;
      _lastMove = _puzzle.solutionMoves.last;
      _feedback = tr('Solution: {moves}', {'moves': _puzzle.solutionMoves.join(' ')});
    });
  }

  void _endSession() {
    if (_sessionOver) return;
    _timer?.cancel();
    setState(() => _sessionOver = true);
    if (!_timedMode) return;
    showDialog(
      context: context,
      barrierDismissible: false,
      builder: (ctx) => AlertDialog(
        title: Text(widget.mode.label),
        content: Text(tr('Puzzles solved: {n}', {'n': _score})),
        actions: [
          FilledButton(
            onPressed: () {
              Navigator.pop(ctx);
              Navigator.pop(context);
            },
            child: Text(tr('Finish')),
          ),
        ],
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.mode.label), actions: [
        if (widget.mode == PuzzleMode.rush) Center(child: Padding(padding: const EdgeInsets.only(right: 16), child: Text(Fmt.clock(_remainingSeconds * 1000), style: const TextStyle(fontSize: 18)))),
        if (widget.mode == PuzzleMode.survival)
          Padding(padding: const EdgeInsets.only(right: 16), child: Row(children: [for (var i = 0; i < _survivalLives; i++) Icon(i < _lives ? Icons.favorite : Icons.favorite_border, color: Colors.red)])),
      ]),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Row(children: [
          Expanded(child: Text(_puzzle.title, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold))),
          Chip(label: Text('ELO ${_puzzle.rating}')),
        ]),
        Text('${_puzzle.themeName} · ${_playerIsWhite ? tr('White to move') : tr('Black to move')}${_timedMode ? ' · ${tr('Score: {n}', {'n': _score})}' : ''}${widget.puzzles.length > 1 ? ' · ${_index + 1}/${widget.puzzles.length}' : ''}'),
        const SizedBox(height: 12),
        ChessBoardView(fen: _position.fen, whiteBottom: _playerIsWhite, interactive: !_finished && !_sessionOver && _position.whiteToMove == _playerIsWhite, onMove: _onMove, lastMove: _lastMove),
        const SizedBox(height: 12),
        Card(
          color: _finished ? (_solved ? Colors.green.shade50 : Colors.red.shade50) : null,
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(_feedback, style: const TextStyle(fontWeight: FontWeight.w600)),
              if (_result != null) ...[
                const SizedBox(height: 4),
                Text(tr('Puzzle rating: {before} → {after} ({change})', {'before': _result!.ratingBefore, 'after': _result!.ratingAfter, 'change': '${_result!.ratingChange >= 0 ? '+' : ''}${_result!.ratingChange}'})),
                Text(tr('Daily streak: {n} days', {'n': _result!.currentStreakDays})),
              ],
            ]),
          ),
        ),
        if (!_timedMode) ...[
          const SizedBox(height: 8),
          Row(children: [
            OutlinedButton(onPressed: _finished && !_solved ? _showSolution : null, child: Text(tr('Show solution'))),
            const Spacer(),
            if (widget.puzzles.length > 1)
              FilledButton(onPressed: _finished ? _next : null, child: Text(tr('Next')))
            else
              FilledButton(onPressed: _finished ? () => Navigator.pop(context) : null, child: Text(tr('Finish'))),
          ]),
          if (!_finished) DisabledReason(reason: tr('The solution and the next puzzle become available once the attempt is over (3 mistakes = failure).')),
        ],
      ]),
    );
  }
}
