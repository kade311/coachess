using System.Diagnostics;
using System.Globalization;

namespace Coachess.Worker.Analysis;

public sealed class SideAnalysis
{
    public double? Overall { get; init; }
    public double? Opening { get; init; }
    public double? Middlegame { get; init; }
    public double? Endgame { get; init; }
    public double? RookEndgame { get; init; }
    public int OpeningBlunders { get; init; }
    public int MiddlegameBlunders { get; init; }
    public int EndgameBlunders { get; init; }
    public int TimeTroubleBlunders { get; init; }
    public int MovesAnalyzed { get; init; }
}

public sealed record GameAnalysisResult(SideAnalysis White, SideAnalysis Black);

public interface IStockfishAnalyzer
{
    Task<GameAnalysisResult> AnalyzeAsync(IReadOnlyList<string> moves, IReadOnlyList<long> clocksMs, long baseTimeMs, CancellationToken cancellationToken);
}

public sealed class StockfishSettings
{
    public StockfishSettings()
    {
        Path = Environment.GetEnvironmentVariable("STOCKFISH_PATH") is { Length: > 0 } path ? path : throw new InvalidOperationException("Environment variable 'STOCKFISH_PATH' is not configured.");
        Depth = int.Parse(Environment.GetEnvironmentVariable("STOCKFISH_DEPTH") ?? throw new InvalidOperationException("Environment variable 'STOCKFISH_DEPTH' is not configured."), CultureInfo.InvariantCulture);
    }

    public string Path { get; }
    public int Depth { get; }
}

public sealed class StockfishAnalyzer(StockfishSettings settings, ILogger<StockfishAnalyzer> logger) : IStockfishAnalyzer
{
    private const double BlunderWinDrop = 30;
    private const double TimeTroubleShare = 0.1;

    public async Task<GameAnalysisResult> AnalyzeAsync(IReadOnlyList<string> moves, IReadOnlyList<long> clocksMs, long baseTimeMs, CancellationToken cancellationToken)
    {
        await using var engine = await UciEngine.StartAsync(settings.Path, cancellationToken);
        var positions = new List<(int WhiteCp, string Fen)>(moves.Count + 1);
        for (var ply = 0; ply <= moves.Count; ply++)
        {
            var prefix = string.Join(' ', moves.Take(ply));
            var fen = await engine.FenAsync(prefix, cancellationToken);
            var sideToMoveCp = await engine.EvaluateAsync(prefix, settings.Depth, cancellationToken);
            var whiteToMove = fen.Split(' ')[1] == "w";
            positions.Add((whiteToMove ? sideToMoveCp : -sideToMoveCp, fen));
        }

        var white = new SideCollector();
        var black = new SideCollector();
        for (var i = 0; i < moves.Count; i++)
        {
            var isWhite = i % 2 == 0;
            var sign = isWhite ? 1 : -1;
            var before = WinPercent(sign * positions[i].WhiteCp);
            var after = WinPercent(sign * positions[i + 1].WhiteCp);
            var drop = Math.Max(0, before - after);
            var accuracy = Math.Clamp(103.1668 * Math.Exp(-0.04354 * drop) - 3.1669, 0, 100);
            var phase = Classify(positions[i].Fen);
            var blunder = drop >= BlunderWinDrop;
            var timeTrouble = i < clocksMs.Count && clocksMs[i] < baseTimeMs * TimeTroubleShare;
            (isWhite ? white : black).Add(phase, accuracy, blunder, blunder && timeTrouble);
        }

        logger.LogInformation("Analyzed {Plies} plies at depth {Depth}", moves.Count, settings.Depth);
        return new GameAnalysisResult(white.Build(), black.Build());
    }

    private static double WinPercent(int cp) => 50 + 50 * (2 / (1 + Math.Exp(-0.00368208 * Math.Clamp(cp, -1500, 1500))) - 1);

    private static MovePhase Classify(string fen)
    {
        var parts = fen.Split(' ');
        var board = parts[0];
        var fullMove = int.Parse(parts[5], CultureInfo.InvariantCulture);
        var queens = board.Count(c => c is 'q' or 'Q');
        var rooks = board.Count(c => c is 'r' or 'R');
        var minors = board.Count(c => c is 'n' or 'N' or 'b' or 'B');
        var nonPawnMaterial = queens * 9 + rooks * 5 + minors * 3;
        var isEndgame = queens == 0 && nonPawnMaterial <= 26 || nonPawnMaterial <= 13;
        if (isEndgame)
        {
            var rookEndgame = queens == 0 && minors == 0 && board.Contains('r') && board.Contains('R');
            return rookEndgame ? MovePhase.RookEndgame : MovePhase.Endgame;
        }

        return fullMove <= 10 ? MovePhase.Opening : MovePhase.Middlegame;
    }

    private enum MovePhase { Opening, Middlegame, Endgame, RookEndgame }

    private sealed class SideCollector
    {
        private readonly Dictionary<MovePhase, List<double>> _accuracy = new()
        {
            [MovePhase.Opening] = [], [MovePhase.Middlegame] = [], [MovePhase.Endgame] = [], [MovePhase.RookEndgame] = []
        };

        private readonly Dictionary<MovePhase, int> _blunders = new() { [MovePhase.Opening] = 0, [MovePhase.Middlegame] = 0, [MovePhase.Endgame] = 0, [MovePhase.RookEndgame] = 0 };
        private int _timeTrouble;

        public void Add(MovePhase phase, double accuracy, bool blunder, bool timeTroubleBlunder)
        {
            _accuracy[phase].Add(accuracy);
            if (blunder)
            {
                _blunders[phase]++;
            }

            if (timeTroubleBlunder)
            {
                _timeTrouble++;
            }
        }

        public SideAnalysis Build()
        {
            var all = _accuracy.Values.SelectMany(v => v).ToList();
            var endgame = _accuracy[MovePhase.Endgame].Concat(_accuracy[MovePhase.RookEndgame]).ToList();
            return new SideAnalysis
            {
                Overall = Mean(all),
                Opening = Mean(_accuracy[MovePhase.Opening]),
                Middlegame = Mean(_accuracy[MovePhase.Middlegame]),
                Endgame = Mean(endgame),
                RookEndgame = Mean(_accuracy[MovePhase.RookEndgame]),
                OpeningBlunders = _blunders[MovePhase.Opening],
                MiddlegameBlunders = _blunders[MovePhase.Middlegame],
                EndgameBlunders = _blunders[MovePhase.Endgame] + _blunders[MovePhase.RookEndgame],
                TimeTroubleBlunders = _timeTrouble,
                MovesAnalyzed = all.Count
            };
        }

        private static double? Mean(List<double> values) => values.Count == 0 ? null : Math.Round(values.Average(), 1);
    }
}

internal sealed class UciEngine : IAsyncDisposable
{
    private readonly Process _process;

    private UciEngine(Process process) => _process = process;

    public static async Task<UciEngine> StartAsync(string path, CancellationToken cancellationToken)
    {
        var process = Process.Start(new ProcessStartInfo
        {
            FileName = path,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Stockfish process could not be started.");
        var engine = new UciEngine(process);
        await engine.SendAsync("uci");
        await engine.ReadUntilAsync(l => l == "uciok", cancellationToken);
        await engine.SendAsync("setoption name Threads value 1");
        await engine.SendAsync("setoption name Hash value 32");
        await engine.SendAsync("isready");
        await engine.ReadUntilAsync(l => l == "readyok", cancellationToken);
        await engine.SendAsync("ucinewgame");
        return engine;
    }

    public async Task<string> FenAsync(string moves, CancellationToken cancellationToken)
    {
        await SendAsync(Position(moves));
        await SendAsync("d");
        var line = await ReadUntilAsync(l => l.StartsWith("Fen:", StringComparison.Ordinal), cancellationToken);
        var fen = line[4..].Trim();
        await SendAsync("isready");
        await ReadUntilAsync(l => l == "readyok", cancellationToken);
        var expectedPlies = string.IsNullOrEmpty(moves) ? 0 : moves.Split(' ').Length;
        var parts = fen.Split(' ');
        var plies = (int.Parse(parts[5], CultureInfo.InvariantCulture) - 1) * 2 + (parts[1] == "b" ? 1 : 0);
        if (plies != expectedPlies)
        {
            throw new InvalidDataException($"Engine ignored an illegal move in sequence (expected {expectedPlies} plies, got {plies}).");
        }

        return fen;
    }

    public async Task<int> EvaluateAsync(string moves, int depth, CancellationToken cancellationToken)
    {
        await SendAsync(Position(moves));
        await SendAsync($"go depth {depth}");
        var score = 0;
        while (true)
        {
            var line = await ReadLineAsync(cancellationToken);
            if (line.StartsWith("bestmove", StringComparison.Ordinal))
            {
                return score;
            }

            var tokens = line.Split(' ');
            var index = Array.IndexOf(tokens, "score");
            if (index >= 0 && index + 2 < tokens.Length)
            {
                var value = int.Parse(tokens[index + 2], CultureInfo.InvariantCulture);
                score = tokens[index + 1] == "mate" ? Math.Sign(value) * (10000 - Math.Abs(value) * 100) : value;
            }
        }
    }

    private static string Position(string moves) => string.IsNullOrEmpty(moves) ? "position startpos" : "position startpos moves " + moves;

    private async Task SendAsync(string command)
    {
        await _process.StandardInput.WriteLineAsync(command);
        await _process.StandardInput.FlushAsync();
    }

    private async Task<string> ReadUntilAsync(Func<string, bool> predicate, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await ReadLineAsync(cancellationToken);
            if (predicate(line))
            {
                return line;
            }
        }
    }

    private async Task<string> ReadLineAsync(CancellationToken cancellationToken)
    {
        var line = await _process.StandardOutput.ReadLineAsync(cancellationToken);
        return line ?? throw new InvalidOperationException("Stockfish process terminated unexpectedly.");
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            await SendAsync("quit");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await _process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                _process.Kill();
            }
        }

        _process.Dispose();
    }
}
