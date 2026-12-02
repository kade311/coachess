"""Generates engine-verified chess puzzles for the Coachess seed data.

Usage: python generate_puzzles.py <path-to-stockfish> <output-json> [seed] [kinds,comma,separated] [max-tries]

Every puzzle is accepted only if Stockfish (MultiPV 2) confirms that the first move
is clearly the best one (unique solution) and that the full solution line is the
engine's principal variation. Motif and game phase are classified with python-chess.
"""
import json
import random
import sys

import chess
import chess.engine

PIECE_VALUES = {chess.PAWN: 1, chess.KNIGHT: 3, chess.BISHOP: 3, chess.ROOK: 5, chess.QUEEN: 9, chess.KING: 0}
TARGET_PER_THEME = 9
DEPTH = 14


def material(board, color):
    return sum(PIECE_VALUES[p.piece_type] for p in board.piece_map().values() if p.color == color)


def place(board, piece, squares_pool, rng, rank_filter=None):
    candidates = [s for s in squares_pool if board.piece_at(s) is None]
    if rank_filter:
        candidates = [s for s in candidates if rank_filter(chess.square_rank(s))]
    if not candidates:
        return False
    board.set_piece_at(rng.choice(candidates), piece)
    return True


def random_position(kind, rng):
    board = chess.Board(None)
    squares = list(chess.SQUARES)
    if kind == "back_rank":
        king_file = rng.choice([5, 6, 7])
        board.set_piece_at(chess.square(king_file, 7), chess.Piece(chess.KING, chess.BLACK))
        for f in range(max(0, king_file - 1), min(8, king_file + 2)):
            board.set_piece_at(chess.square(f, 6), chess.Piece(chess.PAWN, chess.BLACK))
        place(board, chess.Piece(chess.KING, chess.WHITE), squares, rng, lambda r: r <= 1)
        for _ in range(rng.randint(2, 4)):
            place(board, chess.Piece(chess.PAWN, chess.WHITE), squares, rng, lambda r: 1 <= r <= 3)
        place(board, chess.Piece(rng.choice([chess.ROOK, chess.QUEEN]), chess.WHITE), squares, rng, lambda r: r <= 3)
        if rng.random() < 0.6:
            place(board, chess.Piece(chess.ROOK, chess.WHITE), squares, rng, lambda r: r <= 2)
        place(board, chess.Piece(rng.choice([chess.ROOK, chess.QUEEN, chess.BISHOP]), chess.BLACK), squares, rng, lambda r: 2 <= r <= 5)
        for _ in range(rng.randint(0, 2)):
            place(board, chess.Piece(rng.choice([chess.KNIGHT, chess.BISHOP]), chess.BLACK), squares, rng, lambda r: 3 <= r <= 6)
    elif kind == "rook_endgame":
        place(board, chess.Piece(chess.KING, chess.WHITE), squares, rng)
        place(board, chess.Piece(chess.KING, chess.BLACK), squares, rng)
        place(board, chess.Piece(chess.ROOK, chess.WHITE), squares, rng)
        place(board, chess.Piece(chess.ROOK, chess.BLACK), squares, rng)
        for _ in range(rng.randint(1, 3)):
            place(board, chess.Piece(chess.PAWN, chess.WHITE), squares, rng, lambda r: 1 <= r <= 6)
        for _ in range(rng.randint(0, 3)):
            place(board, chess.Piece(chess.PAWN, chess.BLACK), squares, rng, lambda r: 1 <= r <= 6)
    elif kind == "pawn_endgame":
        place(board, chess.Piece(chess.KING, chess.WHITE), squares, rng)
        place(board, chess.Piece(chess.KING, chess.BLACK), squares, rng)
        for _ in range(rng.randint(1, 4)):
            place(board, chess.Piece(chess.PAWN, chess.WHITE), squares, rng, lambda r: 1 <= r <= 6)
        for _ in range(rng.randint(1, 4)):
            place(board, chess.Piece(chess.PAWN, chess.BLACK), squares, rng, lambda r: 1 <= r <= 6)
    else:
        place(board, chess.Piece(chess.KING, chess.WHITE), squares, rng, lambda r: r <= 2)
        place(board, chess.Piece(chess.KING, chess.BLACK), squares, rng, lambda r: r >= 5)
        for color in (chess.WHITE, chess.BLACK):
            pieces = [chess.QUEEN] if rng.random() < 0.6 else []
            pieces += rng.sample([chess.ROOK, chess.ROOK, chess.BISHOP, chess.BISHOP, chess.KNIGHT, chess.KNIGHT], rng.randint(2, 4))
            for pt in pieces:
                place(board, chess.Piece(pt, color), squares, rng)
            for _ in range(rng.randint(2, 5)):
                place(board, chess.Piece(chess.PAWN, color), squares, rng, lambda r: 1 <= r <= 6)
    board.turn = chess.WHITE
    board.castling_rights = chess.BB_EMPTY
    return board


def score_cp(info):
    return info["score"].white().score(mate_score=100000)


def is_endgame(board):
    non_pawn = sum(PIECE_VALUES[p.piece_type] for p in board.piece_map().values() if p.piece_type not in (chess.PAWN, chess.KING))
    return non_pawn <= 13 and not board.pieces(chess.QUEEN, chess.WHITE) and not board.pieces(chess.QUEEN, chess.BLACK)


def classify(board, line, mate_in):
    first = line[0]
    mover = board.piece_at(first.from_square)
    after = board.copy()
    after.push(first)
    only_rooks = all(p.piece_type in (chess.KING, chess.ROOK, chess.PAWN) for p in board.piece_map().values())
    no_pieces = all(p.piece_type in (chess.KING, chess.PAWN) for p in board.piece_map().values())
    if no_pieces:
        return "PawnEndgame", "Endgame"
    if only_rooks and board.pieces(chess.ROOK, chess.WHITE) and board.pieces(chess.ROOK, chess.BLACK):
        return "RookEndgame", "Endgame"
    phase = "Endgame" if is_endgame(board) else "Middlegame"
    if mate_in == 1:
        king_sq = after.king(chess.BLACK)
        if chess.square_rank(king_sq) == 7 and chess.square_rank(first.to_square) == 7 and mover.piece_type in (chess.ROOK, chess.QUEEN):
            return "BackRankMate", phase
        return "MateIn1", phase
    if mate_in == 2:
        return "MateIn2", phase
    attacked_valuable = [s for s in after.attacks(first.to_square)
                         if after.piece_at(s) and after.piece_at(s).color == chess.BLACK
                         and (after.piece_at(s).piece_type == chess.KING or PIECE_VALUES[after.piece_at(s).piece_type] > PIECE_VALUES[mover.piece_type])]
    if len(attacked_valuable) >= 2 and mover.piece_type in (chess.KNIGHT, chess.PAWN, chess.BISHOP, chess.QUEEN):
        return "Fork", phase
    if after.is_check() and mover.piece_type in (chess.BISHOP, chess.ROOK, chess.QUEEN) and len(line) >= 3:
        if line[2].from_square == first.to_square:
            return "Skewer", phase
    for sq, piece in after.piece_map().items():
        if piece.color == chess.BLACK and piece.piece_type != chess.KING and after.is_pinned(chess.BLACK, sq) and PIECE_VALUES[piece.piece_type] >= 3:
            if len(line) >= 3 and line[2].to_square == sq:
                return "Pin", phase
    if board.is_capture(first) and not board.is_attacked_by(chess.BLACK, first.to_square):
        return "HangingPiece", phase
    if len(line) >= 3 and line[2].from_square != first.to_square and after.is_check() and first.from_square != line[2].from_square:
        return "DiscoveredAttack", phase
    return None, phase


def rating_for(theme, length, rng):
    base = {"MateIn1": 900, "BackRankMate": 1100, "HangingPiece": 1000, "Fork": 1350, "Pin": 1450, "Skewer": 1500,
            "DiscoveredAttack": 1600, "MateIn2": 1650, "RookEndgame": 1750, "PawnEndgame": 1700}[theme]
    return int(base + (length - 1) * 60 + rng.randint(-150, 150))


def main():
    engine_path, output = sys.argv[1], sys.argv[2]
    rng = random.Random(int(sys.argv[3]) if len(sys.argv) > 3 else 220334)
    kinds = sys.argv[4].split(",") if len(sys.argv) > 4 else ["back_rank", "tactic", "tactic", "tactic", "rook_endgame", "pawn_endgame"]
    max_tries = int(sys.argv[5]) if len(sys.argv) > 5 else 60000
    engine = chess.engine.SimpleEngine.popen_uci(engine_path)
    buckets = {}
    tries = 0
    while tries < max_tries:
        tries += 1
        kind = rng.choice(kinds)
        board = random_position(kind, rng)
        if not board.is_valid() or board.is_game_over() or board.is_check():
            continue
        if abs(material(board, chess.WHITE) - material(board, chess.BLACK)) > (1 if "endgame" in kind else 2):
            continue
        infos = engine.analyse(board, chess.engine.Limit(depth=DEPTH), multipv=2)
        if len(infos) < 2 or "pv" not in infos[0]:
            continue
        best, second = infos[0], infos[1]
        best_score, second_score = score_cp(best), score_cp(second)
        mate = best["score"].white().mate()
        if mate is not None and mate > 0:
            if second["score"].white().mate() is not None and second["score"].white().mate() > 0:
                continue
            if mate > 2:
                continue
            plies = mate * 2 - 1
        else:
            if best_score < 250 or best_score - second_score < 250:
                continue
            static_eval = engine.analyse(board, chess.engine.Limit(depth=1))
            if score_cp(static_eval) > 150:
                continue
            plies = 5 if "endgame" in kind else 3
        line = best["pv"][:plies]
        if len(line) < min(plies, 1) or len(line) % 2 == 0:
            line = line[: len(line) - 1] if len(line) % 2 == 0 else line
        if not line:
            continue
        theme, phase = classify(board, line, mate if mate and mate > 0 else None)
        if theme is None:
            continue
        bucket = buckets.setdefault(theme, [])
        if len(bucket) >= TARGET_PER_THEME:
            continue
        if any(p["fen"] == board.fen() for p in bucket):
            continue
        bucket.append({
            "fen": board.fen(),
            "solution": [m.uci() for m in line],
            "theme": theme,
            "phase": phase,
            "rating": rating_for(theme, len(line), rng),
            "evaluation": best_score,
        })
        print(f"{theme:16} {len(bucket)}/{TARGET_PER_THEME} after {tries} tries", flush=True)
        save(output, buckets)
    engine.quit()
    save(output, buckets)


def save(output, buckets):
    puzzles = [p for v in buckets.values() for p in v]
    with open(output, "w", encoding="utf-8") as fh:
        json.dump(puzzles, fh, indent=1)


if __name__ == "__main__":
    main()
