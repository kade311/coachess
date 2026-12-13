class ChessMove {
  const ChessMove(this.from, this.to, {this.promotion, this.isCastle = false, this.isEnPassant = false, this.captured});

  final int from;
  final int to;
  final String? promotion;
  final bool isCastle;
  final bool isEnPassant;
  final String? captured;

  String get uci => '${ChessPosition.squareName(from)}${ChessPosition.squareName(to)}${promotion ?? ''}';
}

class ChessPosition {
  ChessPosition._(this.board, this.whiteToMove, this.castling, this.enPassant, this.halfmove, this.fullmove);

  factory ChessPosition.initial() => ChessPosition.fromFen(startFen);

  factory ChessPosition.fromFen(String fen) {
    final parts = fen.trim().split(RegExp(r'\s+'));
    if (parts.length < 4) {
      throw const FormatException('Invalid FEN string.');
    }
    final board = List<String?>.filled(64, null);
    final rows = parts[0].split('/');
    if (rows.length != 8) {
      throw const FormatException('A FEN string must have 8 ranks.');
    }
    for (var r = 0; r < 8; r++) {
      var file = 0;
      for (final ch in rows[r].split('')) {
        final empty = int.tryParse(ch);
        if (empty != null) {
          file += empty;
        } else {
          if (!'pnbrqkPNBRQK'.contains(ch) || file > 7) {
            throw const FormatException('Invalid piece in the FEN string.');
          }
          board[(7 - r) * 8 + file] = ch;
          file++;
        }
      }
      if (file != 8) {
        throw const FormatException('Every FEN rank must have 8 squares.');
      }
    }
    final ep = parts[3] == '-' ? null : squareIndex(parts[3]);
    return ChessPosition._(
      board,
      parts[1] == 'w',
      parts[2] == '-' ? <String>{} : parts[2].split('').toSet(),
      ep,
      parts.length > 4 ? int.tryParse(parts[4]) ?? 0 : 0,
      parts.length > 5 ? int.tryParse(parts[5]) ?? 1 : 1,
    );
  }

  static const startFen = 'rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1';

  final List<String?> board;
  bool whiteToMove;
  Set<String> castling;
  int? enPassant;
  int halfmove;
  int fullmove;

  static String squareName(int index) => '${'abcdefgh'[index % 8]}${index ~/ 8 + 1}';

  static int squareIndex(String name) => (name.codeUnitAt(1) - 49) * 8 + (name.codeUnitAt(0) - 97);

  static bool isWhitePiece(String piece) => piece.toUpperCase() == piece;

  ChessPosition copy() => ChessPosition._(List<String?>.from(board), whiteToMove, Set<String>.from(castling), enPassant, halfmove, fullmove);

  String get fen {
    final buffer = StringBuffer();
    for (var rank = 7; rank >= 0; rank--) {
      var empty = 0;
      for (var file = 0; file < 8; file++) {
        final piece = board[rank * 8 + file];
        if (piece == null) {
          empty++;
        } else {
          if (empty > 0) {
            buffer.write(empty);
            empty = 0;
          }
          buffer.write(piece);
        }
      }
      if (empty > 0) {
        buffer.write(empty);
      }
      if (rank > 0) {
        buffer.write('/');
      }
    }
    final castle = ['K', 'Q', 'k', 'q'].where(castling.contains).join();
    return '$buffer ${whiteToMove ? 'w' : 'b'} ${castle.isEmpty ? '-' : castle} ${enPassant == null ? '-' : squareName(enPassant!)} $halfmove $fullmove';
  }

  int? kingSquare(bool white) {
    final king = white ? 'K' : 'k';
    for (var i = 0; i < 64; i++) {
      if (board[i] == king) {
        return i;
      }
    }
    return null;
  }

  bool isAttacked(int square, bool byWhite) {
    final file = square % 8;
    final rank = square ~/ 8;
    final pawnRank = byWhite ? rank - 1 : rank + 1;
    if (pawnRank >= 0 && pawnRank < 8) {
      for (final df in const [-1, 1]) {
        final f = file + df;
        if (f >= 0 && f < 8 && board[pawnRank * 8 + f] == (byWhite ? 'P' : 'p')) {
          return true;
        }
      }
    }
    for (final d in _knight) {
      final f = file + d[0];
      final r = rank + d[1];
      if (f >= 0 && f < 8 && r >= 0 && r < 8 && board[r * 8 + f] == (byWhite ? 'N' : 'n')) {
        return true;
      }
    }
    for (final d in _king) {
      final f = file + d[0];
      final r = rank + d[1];
      if (f >= 0 && f < 8 && r >= 0 && r < 8 && board[r * 8 + f] == (byWhite ? 'K' : 'k')) {
        return true;
      }
    }
    bool slides(List<List<int>> dirs, String pieces) {
      for (final d in dirs) {
        var f = file + d[0];
        var r = rank + d[1];
        while (f >= 0 && f < 8 && r >= 0 && r < 8) {
          final p = board[r * 8 + f];
          if (p != null) {
            if (isWhitePiece(p) == byWhite && pieces.contains(p.toLowerCase())) {
              return true;
            }
            break;
          }
          f += d[0];
          r += d[1];
        }
      }
      return false;
    }

    return slides(_rook, 'rq') || slides(_bishop, 'bq');
  }

  bool get inCheck {
    final king = kingSquare(whiteToMove);
    return king != null && isAttacked(king, !whiteToMove);
  }

  List<ChessMove> legalMoves() => _pseudoMoves().where((m) {
        final next = copy().._apply(m);
        final king = next.kingSquare(whiteToMove);
        return king != null && !next.isAttacked(king, !whiteToMove);
      }).toList();

  List<ChessMove> legalMovesFrom(int square) => legalMoves().where((m) => m.from == square).toList();

  ChessMove? findMove(String uci) {
    if (uci.length < 4) {
      return null;
    }
    final from = squareIndex(uci.substring(0, 2));
    final to = squareIndex(uci.substring(2, 4));
    final promotion = uci.length > 4 ? uci[4] : null;
    for (final m in legalMoves()) {
      if (m.from == from && m.to == to && m.promotion == promotion) {
        return m;
      }
    }
    return null;
  }

  ChessPosition play(ChessMove move) => copy().._apply(move);

  bool get isCheckmate => inCheck && legalMoves().isEmpty;

  bool get isStalemate => !inCheck && legalMoves().isEmpty;

  bool get isInsufficientMaterial {
    final pieces = board.whereType<String>().where((p) => p.toLowerCase() != 'k').toList();
    if (pieces.isEmpty) {
      return true;
    }
    if (pieces.length == 1 && 'nb'.contains(pieces.first.toLowerCase())) {
      return true;
    }
    // Only bishops left, all on squares of the same colour (same rule as the server).
    final bishops = <int>[];
    for (var i = 0; i < 64; i++) {
      final p = board[i];
      if (p == null || p.toLowerCase() == 'k') continue;
      if (p.toLowerCase() != 'b') return false;
      bishops.add((i ~/ 8 + i % 8) % 2);
    }
    return bishops.toSet().length == 1;
  }

  bool get isFiftyMoveDraw => halfmove >= 100;

  void _apply(ChessMove m) {
    final piece = board[m.from]!;
    final white = isWhitePiece(piece);
    final isPawn = piece.toLowerCase() == 'p';
    final capture = board[m.to] != null || m.isEnPassant;
    board[m.to] = m.promotion == null ? piece : (white ? m.promotion!.toUpperCase() : m.promotion!);
    board[m.from] = null;
    if (m.isEnPassant) {
      board[m.to + (white ? -8 : 8)] = null;
    }
    if (m.isCastle) {
      final rank = m.from ~/ 8;
      if (m.to % 8 == 6) {
        board[rank * 8 + 5] = board[rank * 8 + 7];
        board[rank * 8 + 7] = null;
      } else {
        board[rank * 8 + 3] = board[rank * 8];
        board[rank * 8] = null;
      }
    }
    if (piece == 'K') {
      castling.removeAll(['K', 'Q']);
    } else if (piece == 'k') {
      castling.removeAll(['k', 'q']);
    }
    for (final sq in [m.from, m.to]) {
      if (sq == 0) castling.remove('Q');
      if (sq == 7) castling.remove('K');
      if (sq == 56) castling.remove('q');
      if (sq == 63) castling.remove('k');
    }
    enPassant = isPawn && (m.to - m.from).abs() == 16 ? (m.from + m.to) ~/ 2 : null;
    halfmove = isPawn || capture ? 0 : halfmove + 1;
    if (!white) {
      fullmove++;
    }
    whiteToMove = !whiteToMove;
  }

  List<ChessMove> _pseudoMoves() {
    final moves = <ChessMove>[];
    for (var sq = 0; sq < 64; sq++) {
      final piece = board[sq];
      if (piece == null || isWhitePiece(piece) != whiteToMove) {
        continue;
      }
      final file = sq % 8;
      final rank = sq ~/ 8;
      switch (piece.toLowerCase()) {
        case 'p':
          _pawnMoves(sq, file, rank, moves);
        case 'n':
          _steps(sq, file, rank, _knight, moves);
        case 'b':
          _slides(sq, file, rank, _bishop, moves);
        case 'r':
          _slides(sq, file, rank, _rook, moves);
        case 'q':
          _slides(sq, file, rank, [..._rook, ..._bishop], moves);
        case 'k':
          _steps(sq, file, rank, _king, moves);
          _castleMoves(sq, moves);
      }
    }
    return moves;
  }

  void _pawnMoves(int sq, int file, int rank, List<ChessMove> moves) {
    final dir = whiteToMove ? 1 : -1;
    final startRank = whiteToMove ? 1 : 6;
    final lastRank = whiteToMove ? 7 : 0;
    void add(int to, {String? captured, bool ep = false}) {
      if (to ~/ 8 == lastRank) {
        for (final p in const ['q', 'r', 'b', 'n']) {
          moves.add(ChessMove(sq, to, promotion: p, captured: captured));
        }
      } else {
        moves.add(ChessMove(sq, to, captured: captured, isEnPassant: ep));
      }
    }

    final one = sq + 8 * dir;
    if (one >= 0 && one < 64 && board[one] == null) {
      add(one);
      final two = sq + 16 * dir;
      if (rank == startRank && board[two] == null) {
        moves.add(ChessMove(sq, two));
      }
    }
    for (final df in const [-1, 1]) {
      final f = file + df;
      final r = rank + dir;
      if (f < 0 || f > 7 || r < 0 || r > 7) {
        continue;
      }
      final to = r * 8 + f;
      final target = board[to];
      if (target != null && isWhitePiece(target) != whiteToMove) {
        add(to, captured: target);
      } else if (to == enPassant) {
        add(to, captured: whiteToMove ? 'p' : 'P', ep: true);
      }
    }
  }

  void _steps(int sq, int file, int rank, List<List<int>> dirs, List<ChessMove> moves) {
    for (final d in dirs) {
      final f = file + d[0];
      final r = rank + d[1];
      if (f < 0 || f > 7 || r < 0 || r > 7) {
        continue;
      }
      final target = board[r * 8 + f];
      if (target == null || isWhitePiece(target) != whiteToMove) {
        moves.add(ChessMove(sq, r * 8 + f, captured: target));
      }
    }
  }

  void _slides(int sq, int file, int rank, List<List<int>> dirs, List<ChessMove> moves) {
    for (final d in dirs) {
      var f = file + d[0];
      var r = rank + d[1];
      while (f >= 0 && f < 8 && r >= 0 && r < 8) {
        final target = board[r * 8 + f];
        if (target == null) {
          moves.add(ChessMove(sq, r * 8 + f));
        } else {
          if (isWhitePiece(target) != whiteToMove) {
            moves.add(ChessMove(sq, r * 8 + f, captured: target));
          }
          break;
        }
        f += d[0];
        r += d[1];
      }
    }
  }

  void _castleMoves(int sq, List<ChessMove> moves) {
    final white = whiteToMove;
    final home = white ? 4 : 60;
    if (sq != home || isAttacked(home, !white)) {
      return;
    }
    final rook = white ? 'R' : 'r';
    if (castling.contains(white ? 'K' : 'k') && board[home + 1] == null && board[home + 2] == null && board[home + 3] == rook &&
        !isAttacked(home + 1, !white) && !isAttacked(home + 2, !white)) {
      moves.add(ChessMove(home, home + 2, isCastle: true));
    }
    if (castling.contains(white ? 'Q' : 'q') && board[home - 1] == null && board[home - 2] == null && board[home - 3] == null &&
        board[home - 4] == rook && !isAttacked(home - 1, !white) && !isAttacked(home - 2, !white)) {
      moves.add(ChessMove(home, home - 2, isCastle: true));
    }
  }

  static const _knight = [
    [1, 2], [2, 1], [2, -1], [1, -2], [-1, -2], [-2, -1], [-2, 1], [-1, 2]
  ];
  static const _king = [
    [1, 0], [1, 1], [0, 1], [-1, 1], [-1, 0], [-1, -1], [0, -1], [1, -1]
  ];
  static const _rook = [
    [1, 0], [-1, 0], [0, 1], [0, -1]
  ];
  static const _bishop = [
    [1, 1], [1, -1], [-1, 1], [-1, -1]
  ];
}

enum GameOutcome { ongoing, checkmate, stalemate, insufficientMaterial, fiftyMoves }

GameOutcome outcomeOf(ChessPosition position) {
  if (position.isCheckmate) return GameOutcome.checkmate;
  if (position.isStalemate) return GameOutcome.stalemate;
  if (position.isInsufficientMaterial) return GameOutcome.insufficientMaterial;
  if (position.isFiftyMoveDraw) return GameOutcome.fiftyMoves;
  return GameOutcome.ongoing;
}

bool isValidFen(String fen) {
  try {
    final position = ChessPosition.fromFen(fen);
    return position.kingSquare(true) != null && position.kingSquare(false) != null;
  } on FormatException {
    return false;
  }
}
