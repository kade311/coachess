"""Generates engine-verified Fork, Skewer, Pin and DiscoveredAttack puzzles from tactical patterns.

Usage: python generate_patterns.py <path-to-stockfish> <output-json> [seed]
"""
import json
import random
import sys

import chess
import chess.engine

from generate_puzzles import material, rating_for, score_cp

TARGET = 9
DEPTH = 14


def add_pawns(board, rng, color, count):
    for _ in range(count):
        free = [s for s in chess.SQUARES if board.piece_at(s) is None and 1 <= chess.square_rank(s) <= 6]
        board.set_piece_at(rng.choice(free), chess.Piece(chess.PAWN, color))


def free_square(board, rng, predicate=lambda s: True):
    free = [s for s in chess.SQUARES if board.piece_at(s) is None and predicate(s)]
    return rng.choice(free) if free else None


def fork_position(rng):
    board = chess.Board(None)
    fork_sq = rng.choice([s for s in chess.SQUARES if 2 <= chess.square_rank(s) <= 6])
    targets = list(chess.SquareSet(chess.BB_KNIGHT_ATTACKS[fork_sq]))
    if len(targets) < 3:
        return None
    king_sq, victim_sq = rng.sample(targets, 2)
    board.set_piece_at(king_sq, chess.Piece(chess.KING, chess.BLACK))
    board.set_piece_at(victim_sq, chess.Piece(rng.choice([chess.QUEEN, chess.ROOK]), chess.BLACK))
    origins = [s for s in chess.SquareSet(chess.BB_KNIGHT_ATTACKS[fork_sq]) if board.piece_at(s) is None]
    if not origins:
        return None
    board.set_piece_at(rng.choice(origins), chess.Piece(chess.KNIGHT, chess.WHITE))
    wk = free_square(board, rng, lambda s: chess.square_distance(s, king_sq) > 2)
    board.set_piece_at(wk, chess.Piece(chess.KING, chess.WHITE))
    return board


def skewer_position(rng):
    board = chess.Board(None)
    line_kind = rng.choice(["rank", "file", "diag"])
    for _ in range(50):
        king_sq = rng.choice(chess.SQUARES)
        step = {"rank": rng.choice([1, -1]), "file": rng.choice([8, -8]), "diag": rng.choice([9, -9, 7, -7])}[line_kind]
        behind = king_sq + step * rng.randint(1, 3)
        if not (0 <= behind < 64) or chess.square_distance(king_sq, behind) > 3:
            continue
        ray = chess.SquareSet(chess.ray(king_sq, behind))
        if behind not in ray:
            continue
        between = chess.SquareSet(chess.between(king_sq, behind))
        if any(board.piece_at(s) for s in between):
            continue
        board.set_piece_at(king_sq, chess.Piece(chess.KING, chess.BLACK))
        board.set_piece_at(behind, chess.Piece(rng.choice([chess.QUEEN, chess.ROOK]), chess.BLACK))
        attacker = chess.BISHOP if line_kind == "diag" else chess.ROOK
        check_squares = [s for s in ray if s not in between and s != behind and s != king_sq
                         and chess.square_distance(s, king_sq) >= 2 and board.piece_at(s) is None
                         and (s - king_sq) * step < 0]
        if not check_squares:
            board = chess.Board(None)
            continue
        target = rng.choice(check_squares)
        attacker_board = chess.Board(None)
        attacker_board.set_piece_at(target, chess.Piece(attacker, chess.WHITE))
        reach = [s for s in attacker_board.attacks(target) if board.piece_at(s) is None and s not in ray]
        if not reach:
            board = chess.Board(None)
            continue
        board.set_piece_at(rng.choice(reach), chess.Piece(attacker, chess.WHITE))
        wk = free_square(board, rng, lambda s: chess.square_distance(s, king_sq) > 2)
        board.set_piece_at(wk, chess.Piece(chess.KING, chess.WHITE))
        return board
    return None


def pin_position(rng):
    board = chess.Board(None)
    king_sq = rng.choice([s for s in chess.SQUARES if chess.square_rank(s) >= 5])
    board.set_piece_at(king_sq, chess.Piece(chess.KING, chess.BLACK))
    direction = rng.choice([-9, -7, -8])
    pinned_sq = king_sq + direction * rng.randint(1, 2)
    if not (0 <= pinned_sq < 64) or chess.square_distance(king_sq, pinned_sq) > 2:
        return None
    board.set_piece_at(pinned_sq, chess.Piece(rng.choice([chess.KNIGHT, chess.ROOK, chess.QUEEN]), chess.BLACK))
    attacker = chess.ROOK if direction == -8 else chess.BISHOP
    ray = [s for s in chess.SquareSet(chess.ray(king_sq, pinned_sq)) if (s - pinned_sq) * direction > 0]
    if not ray:
        return None
    target = rng.choice(ray)
    helper = chess.Board(None)
    helper.set_piece_at(target, chess.Piece(attacker, chess.WHITE))
    reach = [s for s in helper.attacks(target) if s not in chess.SquareSet(chess.ray(king_sq, pinned_sq)) and board.piece_at(s) is None]
    if not reach:
        return None
    board.set_piece_at(rng.choice(reach), chess.Piece(attacker, chess.WHITE))
    pawn_sq = free_square(board, rng, lambda s: 1 <= chess.square_rank(s) <= 5)
    board.set_piece_at(pawn_sq, chess.Piece(chess.PAWN, chess.WHITE))
    board.set_piece_at(free_square(board, rng, lambda s: chess.square_rank(s) <= 1), chess.Piece(chess.KING, chess.WHITE))
    return board


def discovered_position(rng):
    board = chess.Board(None)
    king_sq = rng.choice([s for s in chess.SQUARES if chess.square_rank(s) >= 4])
    board.set_piece_at(king_sq, chess.Piece(chess.KING, chess.BLACK))
    queen_sq = free_square(board, rng, lambda s: chess.square_rank(s) >= 3 and chess.square_distance(s, king_sq) >= 2)
    board.set_piece_at(queen_sq, chess.Piece(chess.QUEEN, chess.BLACK))
    file_sq = chess.square(chess.square_file(king_sq), rng.randint(0, 1))
    if board.piece_at(file_sq):
        return None
    board.set_piece_at(file_sq, chess.Piece(chess.ROOK, chess.WHITE))
    between = list(chess.SquareSet(chess.between(file_sq, king_sq)))
    if not between:
        return None
    blocker = rng.choice(between)
    if board.piece_at(blocker):
        return None
    board.set_piece_at(blocker, chess.Piece(rng.choice([chess.KNIGHT, chess.BISHOP]), chess.WHITE))
    board.set_piece_at(free_square(board, rng, lambda s: chess.square_rank(s) <= 1 and chess.square_file(s) != chess.square_file(king_sq)), chess.Piece(chess.KING, chess.WHITE))
    return board


GENERATORS = {"Fork": fork_position, "Skewer": skewer_position, "Pin": pin_position, "DiscoveredAttack": discovered_position}


def verify(engine, board, theme):
    infos = engine.analyse(board, chess.engine.Limit(depth=DEPTH), multipv=2)
    if len(infos) < 2 or "pv" not in infos[0]:
        return None
    best, second = infos[0], infos[1]
    if best["score"].white().mate() is not None:
        return None
    if score_cp(best) < 250 or score_cp(best) - score_cp(second) < 250 or len(best["pv"]) < 3:
        return None
    line = best["pv"][:3]
    first = line[0]
    after = board.copy()
    after.push(first)
    mover = board.piece_at(first.from_square)
    if theme == "Fork":
        attacked = [s for s in after.attacks(first.to_square) if after.piece_at(s) and after.piece_at(s).color == chess.BLACK
                    and after.piece_at(s).piece_type in (chess.KING, chess.QUEEN, chess.ROOK)]
        ok = mover.piece_type == chess.KNIGHT and len(attacked) >= 2
    elif theme == "Skewer":
        ok = after.is_check() and mover.piece_type in (chess.ROOK, chess.BISHOP, chess.QUEEN) and line[2].from_square == first.to_square
    elif theme == "Pin":
        ok = any(after.is_pinned(chess.BLACK, s) for s, p in after.piece_map().items() if p.color == chess.BLACK and p.piece_type != chess.KING)
    else:
        ok = after.is_check() and not board.is_attacked_by(chess.WHITE, board.king(chess.BLACK)) and mover.piece_type in (chess.KNIGHT, chess.BISHOP)
    return [m.uci() for m in line] if ok else None


def main():
    engine_path, output = sys.argv[1], sys.argv[2]
    rng = random.Random(int(sys.argv[3]) if len(sys.argv) > 3 else 7)
    engine = chess.engine.SimpleEngine.popen_uci(engine_path)
    results = {k: [] for k in GENERATORS}
    tries = 0
    while tries < 40000 and any(len(v) < TARGET for v in results.values()):
        tries += 1
        theme = rng.choice([k for k, v in results.items() if len(v) < TARGET])
        board = GENERATORS[theme](rng)
        if board is None:
            continue
        add_pawns(board, rng, chess.WHITE, rng.randint(1, 3))
        add_pawns(board, rng, chess.BLACK, rng.randint(1, 3))
        board.turn = chess.WHITE
        if not board.is_valid() or board.is_check() or board.is_game_over():
            continue
        if material(board, chess.BLACK) - material(board, chess.WHITE) > 12:
            continue
        solution = verify(engine, board, theme)
        if solution is None or any(p["fen"] == board.fen() for p in results[theme]):
            continue
        phase = "Endgame" if len(board.piece_map()) <= 8 else "Middlegame"
        results[theme].append({"fen": board.fen(), "solution": solution, "theme": theme, "phase": phase, "rating": rating_for(theme, 2, rng), "evaluation": 0})
        print(f"{theme:16} {len(results[theme])}/{TARGET} after {tries} tries", flush=True)
        with open(output, "w", encoding="utf-8") as fh:
            json.dump([p for v in results.values() for p in v], fh, indent=1)
    engine.quit()


if __name__ == "__main__":
    main()
