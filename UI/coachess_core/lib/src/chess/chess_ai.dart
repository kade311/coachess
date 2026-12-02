import 'dart:math';

import 'chess_rules.dart';

class ChessAi {
  static const _values = {'p': 100, 'n': 320, 'b': 330, 'r': 500, 'q': 900, 'k': 0};
  static const _mate = 100000;

  static String? bestMove(String fen, int level) {
    final position = ChessPosition.fromFen(fen);
    final moves = position.legalMoves();
    if (moves.isEmpty) {
      return null;
    }
    final random = Random();
    if (level <= 1) {
      final captures = moves.where((m) => m.captured != null).toList();
      final pool = captures.isNotEmpty && random.nextBool() ? captures : moves;
      return pool[random.nextInt(pool.length)].uci;
    }
    final depth = min(level - 1, 3);
    final ordered = _order(moves);
    var best = ordered.first;
    var bestScore = -_mate * 2;
    for (final move in ordered) {
      final score = -_negamax(position.play(move), depth - 1, -_mate * 2, -bestScore) + (level < 4 ? random.nextInt(40) : random.nextInt(8));
      if (score > bestScore) {
        bestScore = score;
        best = move;
      }
    }
    return best.uci;
  }

  static int _negamax(ChessPosition position, int depth, int alpha, int beta) {
    final moves = position.legalMoves();
    if (moves.isEmpty) {
      return position.inCheck ? -_mate : 0;
    }
    if (depth <= 0) {
      return _quiesce(position, alpha, beta, 2);
    }
    for (final move in _order(moves)) {
      final score = -_negamax(position.play(move), depth - 1, -beta, -alpha);
      if (score >= beta) {
        return beta;
      }
      if (score > alpha) {
        alpha = score;
      }
    }
    return alpha;
  }

  static int _quiesce(ChessPosition position, int alpha, int beta, int depth) {
    final stand = evaluate(position);
    if (stand >= beta || depth == 0) {
      return stand;
    }
    if (stand > alpha) {
      alpha = stand;
    }
    for (final move in position.legalMoves().where((m) => m.captured != null)) {
      final score = -_quiesce(position.play(move), -beta, -alpha, depth - 1);
      if (score >= beta) {
        return beta;
      }
      if (score > alpha) {
        alpha = score;
      }
    }
    return alpha;
  }

  static List<ChessMove> _order(List<ChessMove> moves) =>
      [...moves]..sort((a, b) => (_values[b.captured?.toLowerCase()] ?? 0).compareTo(_values[a.captured?.toLowerCase()] ?? 0));

  static int evaluate(ChessPosition position) {
    var score = 0;
    for (var i = 0; i < 64; i++) {
      final piece = position.board[i];
      if (piece == null) {
        continue;
      }
      final file = i % 8;
      final rank = i ~/ 8;
      final center = 7 - ((file - 3.5).abs() + (rank - 3.5).abs()).round();
      final white = ChessPosition.isWhitePiece(piece);
      final type = piece.toLowerCase();
      final value = _values[type]! + (type == 'n' || type == 'b' ? center * 4 : type == 'p' ? (white ? rank : 7 - rank) * 6 + center : center);
      score += white ? value : -value;
    }
    return position.whiteToMove ? score : -score;
  }
}

String? computerMoveIsolate(List<Object> args) => ChessAi.bestMove(args[0] as String, args[1] as int);
