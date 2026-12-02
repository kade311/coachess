import 'package:coachess_core/coachess_core.dart';
import 'package:flutter_test/flutter_test.dart';

int perft(ChessPosition position, int depth) {
  if (depth == 0) return 1;
  var nodes = 0;
  for (final move in position.legalMoves()) {
    nodes += perft(position.play(move), depth - 1);
  }
  return nodes;
}

void main() {
  test('perft from the initial position matches known values', () {
    final start = ChessPosition.initial();
    expect(perft(start, 1), 20);
    expect(perft(start, 2), 400);
    expect(perft(start, 3), 8902);
  });

  test('perft on Kiwipete covers castling, en passant and promotions', () {
    final kiwipete = ChessPosition.fromFen('r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1');
    expect(perft(kiwipete, 1), 48);
    expect(perft(kiwipete, 2), 2039);
  });

  test('back rank mate is detected', () {
    final position = ChessPosition.fromFen('6k1/5ppp/8/8/8/8/5PPP/3R2K1 w - - 0 1');
    final after = position.play(position.findMove('d1d8')!);
    expect(after.isCheckmate, isTrue);
    expect(outcomeOf(after), GameOutcome.checkmate);
  });

  test('FEN round trip keeps the position', () {
    const fen = 'r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1';
    expect(ChessPosition.fromFen(fen).fen, fen);
  });
}
