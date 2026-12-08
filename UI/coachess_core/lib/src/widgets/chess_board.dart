import 'package:flutter/material.dart';

import '../chess/chess_rules.dart';
import '../i18n/i18n.dart';

class ChessBoardView extends StatefulWidget {
  const ChessBoardView({
    super.key,
    required this.fen,
    this.whiteBottom = true,
    this.interactive = false,
    this.onMove,
    this.lastMove,
    this.size,
  });

  final String fen;
  final bool whiteBottom;
  final bool interactive;
  final void Function(String uci)? onMove;
  final String? lastMove;
  final double? size;

  @override
  State<ChessBoardView> createState() => _ChessBoardViewState();
}

class _ChessBoardViewState extends State<ChessBoardView> {
  static const _glyphs = {'k': '♚', 'q': '♛', 'r': '♜', 'b': '♝', 'n': '♞', 'p': '♟'};
  int? _selected;
  List<ChessMove> _targets = [];

  @override
  void didUpdateWidget(covariant ChessBoardView oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.fen != widget.fen) {
      _selected = null;
      _targets = [];
    }
  }

  ChessPosition? get _position => isValidFen(widget.fen) ? ChessPosition.fromFen(widget.fen) : null;

  Future<void> _tap(int square, ChessPosition position) async {
    if (!widget.interactive || widget.onMove == null) {
      return;
    }
    final candidates = _targets.where((m) => m.to == square).toList();
    if (_selected != null && candidates.isNotEmpty) {
      var move = candidates.first;
      if (candidates.length > 1) {
        final promotion = await _askPromotion(position.whiteToMove);
        if (promotion == null) {
          return;
        }
        move = candidates.firstWhere((m) => m.promotion == promotion);
      }
      setState(() {
        _selected = null;
        _targets = [];
      });
      widget.onMove!(move.uci);
      return;
    }
    final piece = position.board[square];
    if (piece != null && ChessPosition.isWhitePiece(piece) == position.whiteToMove) {
      setState(() {
        _selected = square;
        _targets = position.legalMovesFrom(square);
      });
    } else {
      setState(() {
        _selected = null;
        _targets = [];
      });
    }
  }

  Future<String?> _askPromotion(bool white) => showDialog<String>(
        context: context,
        builder: (ctx) => SimpleDialog(
          title: Text(tr('Pawn promotion')),
          children: [
            for (final p in const ['q', 'r', 'b', 'n'])
              SimpleDialogOption(
                onPressed: () => Navigator.pop(ctx, p),
                child: Text('${_glyphs[p]}  ${{'q': tr('Queen'), 'r': tr('Rook'), 'b': tr('Bishop'), 'n': tr('Knight')}[p]}', style: const TextStyle(fontSize: 20)),
              ),
          ],
        ),
      );

  @override
  Widget build(BuildContext context) {
    final position = _position;
    if (position == null) {
      return AspectRatio(
        aspectRatio: 1,
        child: Container(
          color: Colors.grey.shade200,
          alignment: Alignment.center,
          child: Text(tr('Invalid position (FEN)')),
        ),
      );
    }
    final last = widget.lastMove != null && widget.lastMove!.length >= 4
        ? {ChessPosition.squareIndex(widget.lastMove!.substring(0, 2)), ChessPosition.squareIndex(widget.lastMove!.substring(2, 4))}
        : <int>{};
    final checkSquare = position.inCheck ? position.kingSquare(position.whiteToMove) : null;
    return LayoutBuilder(builder: (context, constraints) {
      final side = widget.size ?? (constraints.maxWidth.isFinite ? constraints.maxWidth : 320.0);
      final cell = side / 8;
      return SizedBox(
        width: side,
        height: side,
        child: Column(children: [
          for (var row = 0; row < 8; row++)
            Row(children: [
              for (var col = 0; col < 8; col++)
                _square(position, widget.whiteBottom ? (7 - row) * 8 + col : row * 8 + (7 - col), cell, last, checkSquare, row, col),
            ]),
        ]),
      );
    });
  }

  Widget _square(ChessPosition position, int index, double cell, Set<int> last, int? checkSquare, int row, int col) {
    final file = index % 8;
    final rank = index ~/ 8;
    final light = (file + rank) % 2 == 1;
    var color = light ? const Color(0xFFEEEED2) : const Color(0xFF769656);
    if (last.contains(index)) color = Color.alphaBlend(const Color(0x66F6F669), color);
    if (_selected == index) color = Color.alphaBlend(const Color(0x88BACA2B), color);
    if (checkSquare == index) color = Color.alphaBlend(const Color(0x99E53935), color);
    final piece = position.board[index];
    final isTarget = _targets.any((m) => m.to == index);
    return GestureDetector(
      onTap: () => _tap(index, position),
      child: Container(
        width: cell,
        height: cell,
        color: color,
        child: Stack(alignment: Alignment.center, children: [
          if (col == 0)
            Positioned(left: 2, top: 1, child: Text('${rank + 1}', style: TextStyle(fontSize: cell * 0.16, color: light ? const Color(0xFF769656) : const Color(0xFFEEEED2)))),
          if (row == 7)
            Positioned(right: 2, bottom: 0, child: Text('abcdefgh'[file], style: TextStyle(fontSize: cell * 0.16, color: light ? const Color(0xFF769656) : const Color(0xFFEEEED2)))),
          // ♟ (U+265F) is an emoji code point: Android draws it as a black emoji and ignores the
          // text colour, so pawns are painted as vector shapes instead of using the glyph.
          if (piece != null && piece.toLowerCase() == 'p')
            CustomPaint(size: Size.square(cell * 0.8), painter: PawnPainter(white: ChessPosition.isWhitePiece(piece)))
          else if (piece != null)
            Text(
              _glyphs[piece.toLowerCase()]!,
              style: TextStyle(
                fontSize: cell * 0.72,
                height: 1.1,
                color: ChessPosition.isWhitePiece(piece) ? Colors.white : const Color(0xFF1B1B1B),
                shadows: ChessPosition.isWhitePiece(piece)
                    ? const [Shadow(color: Colors.black, blurRadius: 1.5), Shadow(color: Colors.black, offset: Offset(0.6, 0.6))]
                    : const [Shadow(color: Colors.white54, blurRadius: 1)],
              ),
            ),
          if (isTarget)
            Container(
              width: piece == null ? cell * 0.28 : cell * 0.9,
              height: piece == null ? cell * 0.28 : cell * 0.9,
              decoration: BoxDecoration(
                shape: BoxShape.circle,
                color: piece == null ? const Color(0x55000000) : null,
                border: piece == null ? null : Border.all(color: const Color(0x55000000), width: 4),
              ),
            ),
        ]),
      ),
    );
  }
}

/// Pawn drawn from simple vector shapes so it keeps its colour on every platform.
class PawnPainter extends CustomPainter {
  const PawnPainter({required this.white});

  final bool white;

  @override
  void paint(Canvas canvas, Size size) {
    final w = size.width;
    final h = size.height;
    final head = Path()..addOval(Rect.fromCircle(center: Offset(w * 0.5, h * 0.27), radius: w * 0.13));
    final collar = Path()..addRRect(RRect.fromLTRBR(w * 0.37, h * 0.40, w * 0.63, h * 0.47, Radius.circular(w * 0.03)));
    final body = Path()
      ..moveTo(w * 0.42, h * 0.46)
      ..quadraticBezierTo(w * 0.41, h * 0.64, w * 0.30, h * 0.77)
      ..lineTo(w * 0.70, h * 0.77)
      ..quadraticBezierTo(w * 0.59, h * 0.64, w * 0.58, h * 0.46)
      ..close();
    final base = Path()..addRRect(RRect.fromLTRBR(w * 0.24, h * 0.76, w * 0.76, h * 0.88, Radius.circular(w * 0.04)));
    var shape = Path.combine(PathOperation.union, head, collar);
    shape = Path.combine(PathOperation.union, shape, body);
    shape = Path.combine(PathOperation.union, shape, base);

    canvas.drawPath(shape, Paint()..color = white ? Colors.white : const Color(0xFF1B1B1B));
    canvas.drawPath(
      shape,
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = w * (white ? 0.045 : 0.03)
        ..strokeJoin = StrokeJoin.round
        ..color = white ? Colors.black : Colors.white54,
    );
  }

  @override
  bool shouldRepaint(covariant PawnPainter oldDelegate) => oldDelegate.white != white;
}
