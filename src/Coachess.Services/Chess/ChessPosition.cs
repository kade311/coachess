namespace Coachess.Services.Chess;

public enum ChessOutcome { Ongoing, Checkmate, Stalemate, InsufficientMaterial, FiftyMoveRule }

public readonly record struct ChessMove(int From, int To, char? Promotion = null, bool IsCastle = false, bool IsEnPassant = false)
{
    public string Uci => $"{ChessPosition.SquareName(From)}{ChessPosition.SquareName(To)}{Promotion}";
}

/// <summary>
/// Chess rules used by the server to validate moves and to decide how a game ended.
/// The Flutter apps have their own copy only for drawing the board and highlighting moves.
/// </summary>
public sealed class ChessPosition
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private static readonly (int F, int R)[] KnightSteps = [(1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)];
    private static readonly (int F, int R)[] KingSteps = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];
    private static readonly (int F, int R)[] RookDirections = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    private static readonly (int F, int R)[] BishopDirections = [(1, 1), (1, -1), (-1, 1), (-1, -1)];
    private static readonly (int F, int R)[] QueenDirections = [.. RookDirections, .. BishopDirections];
    private static readonly char[] PromotionPieces = ['q', 'r', 'b', 'n'];

    private readonly char?[] _board;
    private readonly HashSet<char> _castling;

    private ChessPosition(char?[] board, bool whiteToMove, HashSet<char> castling, int? enPassant, int halfmove, int fullmove)
    {
        _board = board;
        WhiteToMove = whiteToMove;
        _castling = castling;
        EnPassant = enPassant;
        Halfmove = halfmove;
        Fullmove = fullmove;
    }

    public bool WhiteToMove { get; private set; }

    public int? EnPassant { get; private set; }

    public int Halfmove { get; private set; }

    public int Fullmove { get; private set; }

    public static ChessPosition Initial() => FromFen(StartFen);

    public static ChessPosition FromFen(string fen)
    {
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
        {
            throw new FormatException("Invalid FEN string.");
        }

        var ranks = parts[0].Split('/');
        if (ranks.Length != 8)
        {
            throw new FormatException("A FEN string must have 8 ranks.");
        }

        var board = new char?[64];
        for (var r = 0; r < 8; r++)
        {
            var file = 0;
            foreach (var ch in ranks[r])
            {
                if (char.IsDigit(ch))
                {
                    file += ch - '0';
                }
                else
                {
                    if (!"pnbrqkPNBRQK".Contains(ch) || file > 7)
                    {
                        throw new FormatException("Invalid piece in the FEN string.");
                    }

                    board[(7 - r) * 8 + file] = ch;
                    file++;
                }
            }

            if (file != 8)
            {
                throw new FormatException("Every FEN rank must have 8 squares.");
            }
        }

        return new ChessPosition(
            board,
            parts[1] == "w",
            parts[2] == "-" ? [] : [.. parts[2]],
            parts[3] == "-" ? null : SquareIndex(parts[3]),
            parts.Length > 4 && int.TryParse(parts[4], out var half) ? half : 0,
            parts.Length > 5 && int.TryParse(parts[5], out var full) ? full : 1);
    }

    /// <summary>Plays the given UCI moves from the starting position. Returns null if one of them is illegal.</summary>
    public static ChessPosition? Replay(IEnumerable<string> uciMoves, out int illegalMoveIndex)
    {
        var position = Initial();
        var index = 0;
        foreach (var uci in uciMoves)
        {
            if (!position.TryPlay(uci))
            {
                illegalMoveIndex = index;
                return null;
            }

            index++;
        }

        illegalMoveIndex = -1;
        return position;
    }

    public static string SquareName(int index) => $"{"abcdefgh"[index % 8]}{index / 8 + 1}";

    public static int SquareIndex(string name)
    {
        if (name.Length != 2 || name[0] is < 'a' or > 'h' || name[1] is < '1' or > '8')
        {
            throw new FormatException("Invalid square name.");
        }

        return (name[1] - '1') * 8 + (name[0] - 'a');
    }

    public char? PieceAt(string square) => _board[SquareIndex(square)];

    public bool InCheck
    {
        get
        {
            var king = KingSquare(WhiteToMove);
            return king is not null && IsAttacked(king.Value, !WhiteToMove);
        }
    }

    public bool IsCheckmate => InCheck && LegalMoves().Count == 0;

    public bool IsStalemate => !InCheck && LegalMoves().Count == 0;

    /// <summary>
    /// Neither side can mate: only kings, a king with one minor piece against a bare king,
    /// or kings with bishops that all stand on squares of the same colour.
    /// </summary>
    public bool IsInsufficientMaterial
    {
        get
        {
            var pieces = Enumerable.Range(0, 64).Where(i => _board[i] is { } p && char.ToLowerInvariant(p) != 'k')
                .Select(i => (Square: i, Piece: char.ToLowerInvariant(_board[i]!.Value))).ToList();
            if (pieces.Count == 0)
            {
                return true;
            }

            if (pieces.Count == 1 && pieces[0].Piece is 'n' or 'b')
            {
                return true;
            }

            return pieces.All(p => p.Piece == 'b') && pieces.Select(p => (p.Square / 8 + p.Square % 8) % 2).Distinct().Count() == 1;
        }
    }

    public bool IsFiftyMoveDraw => Halfmove >= 100;

    public ChessOutcome Outcome
    {
        get
        {
            var noMoves = LegalMoves().Count == 0;
            if (noMoves)
            {
                return InCheck ? ChessOutcome.Checkmate : ChessOutcome.Stalemate;
            }

            if (IsInsufficientMaterial)
            {
                return ChessOutcome.InsufficientMaterial;
            }

            return IsFiftyMoveDraw ? ChessOutcome.FiftyMoveRule : ChessOutcome.Ongoing;
        }
    }

    public IReadOnlyList<ChessMove> LegalMoves()
    {
        var mover = WhiteToMove;
        return PseudoMoves().Where(m =>
        {
            var next = Copy();
            next.Apply(m);
            var king = next.KingSquare(mover);
            return king is not null && !next.IsAttacked(king.Value, !mover);
        }).ToList();
    }

    public ChessMove? FindMove(string uci)
    {
        if (uci.Length is < 4 or > 5)
        {
            return null;
        }

        int from, to;
        try
        {
            from = SquareIndex(uci[..2]);
            to = SquareIndex(uci[2..4]);
        }
        catch (FormatException)
        {
            return null;
        }

        char? promotion = uci.Length == 5 ? char.ToLowerInvariant(uci[4]) : null;
        foreach (var move in LegalMoves())
        {
            if (move.From == from && move.To == to && move.Promotion == promotion)
            {
                return move;
            }
        }

        return null;
    }

    /// <summary>Plays the move if it is legal in this position.</summary>
    public bool TryPlay(string uci)
    {
        var move = FindMove(uci);
        if (move is null)
        {
            return false;
        }

        Apply(move.Value);
        return true;
    }

    public string Fen
    {
        get
        {
            var rows = new List<string>();
            for (var rank = 7; rank >= 0; rank--)
            {
                var row = new System.Text.StringBuilder();
                var empty = 0;
                for (var file = 0; file < 8; file++)
                {
                    if (_board[rank * 8 + file] is { } piece)
                    {
                        if (empty > 0)
                        {
                            row.Append(empty);
                            empty = 0;
                        }

                        row.Append(piece);
                    }
                    else
                    {
                        empty++;
                    }
                }

                if (empty > 0)
                {
                    row.Append(empty);
                }

                rows.Add(row.ToString());
            }

            var castle = string.Concat("KQkq".Where(_castling.Contains));
            return $"{string.Join('/', rows)} {(WhiteToMove ? 'w' : 'b')} {(castle.Length == 0 ? "-" : castle)} {(EnPassant is null ? "-" : SquareName(EnPassant.Value))} {Halfmove} {Fullmove}";
        }
    }

    private ChessPosition Copy() => new((char?[])_board.Clone(), WhiteToMove, [.. _castling], EnPassant, Halfmove, Fullmove);

    private static bool IsWhite(char piece) => char.IsUpper(piece);

    private static bool OnBoard(int file, int rank) => file is >= 0 and < 8 && rank is >= 0 and < 8;

    private int? KingSquare(bool white)
    {
        var king = white ? 'K' : 'k';
        for (var i = 0; i < 64; i++)
        {
            if (_board[i] == king)
            {
                return i;
            }
        }

        return null;
    }

    private bool IsAttacked(int square, bool byWhite)
    {
        var file = square % 8;
        var rank = square / 8;
        var pawnRank = byWhite ? rank - 1 : rank + 1;
        foreach (var df in new[] { -1, 1 })
        {
            if (OnBoard(file + df, pawnRank) && _board[pawnRank * 8 + file + df] == (byWhite ? 'P' : 'p'))
            {
                return true;
            }
        }

        if (KnightSteps.Any(d => OnBoard(file + d.F, rank + d.R) && _board[(rank + d.R) * 8 + file + d.F] == (byWhite ? 'N' : 'n')) ||
            KingSteps.Any(d => OnBoard(file + d.F, rank + d.R) && _board[(rank + d.R) * 8 + file + d.F] == (byWhite ? 'K' : 'k')))
        {
            return true;
        }

        return SlidingAttack(RookDirections, "rq") || SlidingAttack(BishopDirections, "bq");

        bool SlidingAttack((int F, int R)[] directions, string attackers)
        {
            foreach (var d in directions)
            {
                var f = file + d.F;
                var r = rank + d.R;
                while (OnBoard(f, r))
                {
                    if (_board[r * 8 + f] is { } piece)
                    {
                        if (IsWhite(piece) == byWhite && attackers.Contains(char.ToLowerInvariant(piece)))
                        {
                            return true;
                        }

                        break;
                    }

                    f += d.F;
                    r += d.R;
                }
            }

            return false;
        }
    }

    private void Apply(ChessMove m)
    {
        var piece = _board[m.From]!.Value;
        var white = IsWhite(piece);
        var isPawn = char.ToLowerInvariant(piece) == 'p';
        var capture = _board[m.To] is not null || m.IsEnPassant;
        _board[m.To] = m.Promotion is null ? piece : white ? char.ToUpperInvariant(m.Promotion.Value) : m.Promotion.Value;
        _board[m.From] = null;
        if (m.IsEnPassant)
        {
            _board[m.To + (white ? -8 : 8)] = null;
        }

        if (m.IsCastle)
        {
            var rank = m.From / 8;
            if (m.To % 8 == 6)
            {
                _board[rank * 8 + 5] = _board[rank * 8 + 7];
                _board[rank * 8 + 7] = null;
            }
            else
            {
                _board[rank * 8 + 3] = _board[rank * 8];
                _board[rank * 8] = null;
            }
        }

        if (piece == 'K')
        {
            _castling.Remove('K');
            _castling.Remove('Q');
        }
        else if (piece == 'k')
        {
            _castling.Remove('k');
            _castling.Remove('q');
        }

        foreach (var square in new[] { m.From, m.To })
        {
            switch (square)
            {
                case 0: _castling.Remove('Q'); break;
                case 7: _castling.Remove('K'); break;
                case 56: _castling.Remove('q'); break;
                case 63: _castling.Remove('k'); break;
            }
        }

        EnPassant = isPawn && Math.Abs(m.To - m.From) == 16 ? (m.From + m.To) / 2 : null;
        Halfmove = isPawn || capture ? 0 : Halfmove + 1;
        if (!white)
        {
            Fullmove++;
        }

        WhiteToMove = !WhiteToMove;
    }

    private List<ChessMove> PseudoMoves()
    {
        var moves = new List<ChessMove>();
        for (var square = 0; square < 64; square++)
        {
            if (_board[square] is not { } piece || IsWhite(piece) != WhiteToMove)
            {
                continue;
            }

            switch (char.ToLowerInvariant(piece))
            {
                case 'p': PawnMoves(square, moves); break;
                case 'n': StepMoves(square, KnightSteps, moves); break;
                case 'b': SlideMoves(square, BishopDirections, moves); break;
                case 'r': SlideMoves(square, RookDirections, moves); break;
                case 'q': SlideMoves(square, QueenDirections, moves); break;
                case 'k':
                    StepMoves(square, KingSteps, moves);
                    CastleMoves(square, moves);
                    break;
            }
        }

        return moves;
    }

    private void PawnMoves(int square, List<ChessMove> moves)
    {
        var file = square % 8;
        var rank = square / 8;
        var dir = WhiteToMove ? 1 : -1;
        var startRank = WhiteToMove ? 1 : 6;
        var lastRank = WhiteToMove ? 7 : 0;

        void Add(int to, bool enPassant = false)
        {
            if (to / 8 == lastRank)
            {
                moves.AddRange(PromotionPieces.Select(p => new ChessMove(square, to, p)));
            }
            else
            {
                moves.Add(new ChessMove(square, to, IsEnPassant: enPassant));
            }
        }

        var one = square + 8 * dir;
        if (one is >= 0 and < 64 && _board[one] is null)
        {
            Add(one);
            var two = square + 16 * dir;
            if (rank == startRank && _board[two] is null)
            {
                moves.Add(new ChessMove(square, two));
            }
        }

        foreach (var df in new[] { -1, 1 })
        {
            var f = file + df;
            var r = rank + dir;
            if (!OnBoard(f, r))
            {
                continue;
            }

            var to = r * 8 + f;
            if (_board[to] is { } target && IsWhite(target) != WhiteToMove)
            {
                Add(to);
            }
            else if (to == EnPassant)
            {
                Add(to, enPassant: true);
            }
        }
    }

    private void StepMoves(int square, (int F, int R)[] steps, List<ChessMove> moves)
    {
        var file = square % 8;
        var rank = square / 8;
        foreach (var d in steps)
        {
            var f = file + d.F;
            var r = rank + d.R;
            if (OnBoard(f, r) && (_board[r * 8 + f] is not { } target || IsWhite(target) != WhiteToMove))
            {
                moves.Add(new ChessMove(square, r * 8 + f));
            }
        }
    }

    private void SlideMoves(int square, (int F, int R)[] directions, List<ChessMove> moves)
    {
        var file = square % 8;
        var rank = square / 8;
        foreach (var d in directions)
        {
            var f = file + d.F;
            var r = rank + d.R;
            while (OnBoard(f, r))
            {
                if (_board[r * 8 + f] is { } target)
                {
                    if (IsWhite(target) != WhiteToMove)
                    {
                        moves.Add(new ChessMove(square, r * 8 + f));
                    }

                    break;
                }

                moves.Add(new ChessMove(square, r * 8 + f));
                f += d.F;
                r += d.R;
            }
        }
    }

    private void CastleMoves(int square, List<ChessMove> moves)
    {
        var white = WhiteToMove;
        var home = white ? 4 : 60;
        if (square != home || IsAttacked(home, !white))
        {
            return;
        }

        var rook = white ? 'R' : 'r';
        if (_castling.Contains(white ? 'K' : 'k') && _board[home + 1] is null && _board[home + 2] is null && _board[home + 3] == rook &&
            !IsAttacked(home + 1, !white) && !IsAttacked(home + 2, !white))
        {
            moves.Add(new ChessMove(home, home + 2, IsCastle: true));
        }

        if (_castling.Contains(white ? 'Q' : 'q') && _board[home - 1] is null && _board[home - 2] is null && _board[home - 3] is null &&
            _board[home - 4] == rook && !IsAttacked(home - 1, !white) && !IsAttacked(home - 2, !white))
        {
            moves.Add(new ChessMove(home, home - 2, IsCastle: true));
        }
    }
}
