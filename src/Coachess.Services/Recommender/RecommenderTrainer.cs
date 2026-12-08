using System.Text.Json;
using Coachess.Model.Enums;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Coachess.Services.Recommender;

public sealed record TrainingOutcome(bool Trained, bool Activated, int? Version, string Message);

public interface IRecommenderTrainer
{
    Task<TrainingOutcome> TrainAsync(int? triggeredByUserId, bool activateIfBetter, CancellationToken ct);
}

public sealed class RecommenderTrainer(CoachessDbContext db, CoachessSettings settings, ILogger<RecommenderTrainer> logger) : IRecommenderTrainer
{
    private const int Seed = 220334;
    private const int MaxTrainingRows = 200_000;

    public async Task<TrainingOutcome> TrainAsync(int? triggeredByUserId, bool activateIfBetter, CancellationToken ct)
    {
        var rows = await BuildDatasetAsync(ct);
        if (rows.Count < settings.RecommenderMinTrainingSamples)
        {
            var message = $"Not enough data for training ({rows.Count} < {settings.RecommenderMinTrainingSamples}).";
            logger.LogWarning("{Message}", message);
            return new TrainingOutcome(false, false, null, message);
        }

        var ml = new MLContext(Seed);
        var splitIndex = (int)(rows.Count * 0.8);
        var train = ml.Data.LoadFromEnumerable(rows.Take(splitIndex));
        var test = ml.Data.LoadFromEnumerable(rows.Skip(splitIndex));
        var all = ml.Data.LoadFromEnumerable(rows);

        var boostedPipeline = ml.Transforms.Concatenate("Features", FeatureCatalog.Names)
            .Append(ml.BinaryClassification.Trainers.FastTree(new Microsoft.ML.Trainers.FastTree.FastTreeBinaryTrainer.Options
            {
                LabelColumnName = nameof(PuzzleFeatureRow.Label),
                FeatureColumnName = "Features",
                NumberOfLeaves = 8,
                NumberOfTrees = 300,
                MinimumExampleCountPerLeaf = 25,
                LearningRate = 0.04,
                FeatureFraction = 0.9,
                Seed = Seed
            }));
        var baselinePipeline = ml.Transforms.Concatenate("Features", FeatureCatalog.Names)
            .Append(ml.Transforms.NormalizeMeanVariance("Features"))
            .Append(ml.BinaryClassification.Trainers.SdcaLogisticRegression(labelColumnName: nameof(PuzzleFeatureRow.Label), featureColumnName: "Features"));

        var boosted = boostedPipeline.Fit(train);
        var baseline = baselinePipeline.Fit(train);
        var boostedMetrics = ml.BinaryClassification.Evaluate(boosted.Transform(test), nameof(PuzzleFeatureRow.Label));
        var baselineMetrics = ml.BinaryClassification.Evaluate(baseline.Transform(test), nameof(PuzzleFeatureRow.Label));
        logger.LogInformation("FastTree AUC={Auc:F4} F1={F1:F4}; LogisticRegression AUC={BaseAuc:F4}", boostedMetrics.AreaUnderRocCurve, boostedMetrics.F1Score, baselineMetrics.AreaUnderRocCurve);

        var useBoosted = boostedMetrics.AreaUnderRocCurve >= baselineMetrics.AreaUnderRocCurve;
        var chosenMetrics = useBoosted ? boostedMetrics : baselineMetrics;
        var importance = useBoosted
            ? Importance(ml.BinaryClassification.PermutationFeatureImportance(boosted.LastTransformer, boosted.Transform(test), nameof(PuzzleFeatureRow.Label), permutationCount: 3))
            : Importance(ml.BinaryClassification.PermutationFeatureImportance(baseline.LastTransformer, baseline.Transform(test), nameof(PuzzleFeatureRow.Label), permutationCount: 3));

        ITransformer final = useBoosted ? boostedPipeline.Fit(all) : baselinePipeline.Fit(all);
        byte[] modelBytes;
        using (var stream = new MemoryStream())
        {
            ml.Model.Save(final, all.Schema, stream);
            modelBytes = stream.ToArray();
        }

        var baselineValues = FeatureCatalog.All.ToDictionary(f => f.Name, f => (double)rows.Average(r => f.Get(r)));
        var version = (await db.RecommenderModels.MaxAsync(m => (int?)m.Version, ct) ?? 0) + 1;
        var current = await db.RecommenderModels.Where(m => m.IsActive).Select(m => new { m.Id, m.Auc }).FirstOrDefaultAsync(ct);
        var activate = activateIfBetter && chosenMetrics.AreaUnderRocCurve >= settings.RecommenderMinAuc
                                        && (current is null || chosenMetrics.AreaUnderRocCurve >= current.Auc - 0.01);
        var model = new RecommenderModel
        {
            Version = version,
            Algorithm = useBoosted ? "FastTree (gradient boosted trees)" : "SDCA Logistic Regression",
            TrainedAt = DateTime.UtcNow,
            TrainingSamples = splitIndex,
            TestSamples = rows.Count - splitIndex,
            Auc = Round(chosenMetrics.AreaUnderRocCurve),
            Accuracy = Round(chosenMetrics.Accuracy),
            F1Score = Round(chosenMetrics.F1Score),
            LogLoss = Round(chosenMetrics.LogLoss),
            BaselineAuc = Round(useBoosted ? baselineMetrics.AreaUnderRocCurve : boostedMetrics.AreaUnderRocCurve),
            FeatureImportanceJson = JsonSerializer.Serialize(importance),
            FeatureBaselineJson = JsonSerializer.Serialize(baselineValues),
            ModelData = modelBytes,
            IsActive = false,
            TriggeredByUserId = triggeredByUserId
        };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (activate)
        {
            await db.RecommenderModels.Where(m => m.IsActive).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, false), ct);
            model.IsActive = true;
        }

        db.RecommenderModels.Add(model);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var summary = $"Model v{version} ({model.Algorithm}) trained on {rows.Count} samples: AUC={model.Auc:F3}, F1={model.F1Score:F3}, baseline AUC={model.BaselineAuc:F3}. {(activate ? "Activated." : "Not activated (worse than the active model or below the threshold).")}";
        logger.LogInformation("{Summary}", summary);
        return new TrainingOutcome(true, activate, version, summary);
    }

    private async Task<List<PuzzleFeatureRow>> BuildDatasetAsync(CancellationToken ct)
    {
        var puzzles = await LearningDataLoader.LoadPuzzlesAsync(db, ct);
        var attempts = await LearningDataLoader.Attempts(db).Take(MaxTrainingRows).ToListAsync(ct);
        var analyses = (await LearningDataLoader.Analyses(db).ToListAsync(ct)).GroupBy(a => a.UserId).ToDictionary(g => g.Key, g => g.ToList());
        var states = new Dictionary<int, UserLearningState>();
        var analysisCursor = new Dictionary<int, int>();
        var puzzleStats = new Dictionary<int, PuzzleGlobalStats>();
        var rows = new List<PuzzleFeatureRow>(attempts.Count);

        foreach (var attempt in attempts)
        {
            if (!puzzles.TryGetValue(attempt.PuzzleId, out var puzzle))
            {
                continue;
            }

            if (!states.TryGetValue(attempt.UserId, out var state))
            {
                state = new UserLearningState { PuzzleRating = attempt.RatingBefore, GameRating = attempt.GameRating };
                states[attempt.UserId] = state;
            }

            if (analyses.TryGetValue(attempt.UserId, out var userAnalyses))
            {
                var cursor = analysisCursor.GetValueOrDefault(attempt.UserId);
                while (cursor < userAnalyses.Count && userAnalyses[cursor].CreatedAt < attempt.CreatedAt)
                {
                    state.ApplyAnalysis(userAnalyses[cursor]);
                    cursor++;
                }

                analysisCursor[attempt.UserId] = cursor;
            }

            state.PuzzleRating = attempt.RatingBefore;
            state.GameRating = attempt.GameRating;
            if (!puzzleStats.TryGetValue(puzzle.Id, out var stats))
            {
                stats = new PuzzleGlobalStats();
                puzzleStats[puzzle.Id] = stats;
            }

            var row = state.BuildFeatures(puzzle, stats, attempt.CreatedAt, attempt.Mode is PuzzleMode.Rush or PuzzleMode.Survival);
            row.Label = attempt.Solved;
            rows.Add(row);

            state.ApplyAttempt(attempt, puzzle, attempt.RatingBefore);
            stats.Attempts++;
            if (attempt.Solved)
            {
                stats.Solved++;
            }
        }

        return rows;
    }

    private static List<FeatureImportanceEntry> Importance(System.Collections.Immutable.ImmutableArray<BinaryClassificationMetricsStatistics> pfi) =>
        FeatureCatalog.All.Select((f, i) => new FeatureImportanceEntry(f.Name, Round(-pfi[i].AreaUnderRocCurve.Mean)))
            .OrderByDescending(x => x.AucDrop).ToList();

    private static double Round(double value) => double.IsFinite(value) ? Math.Round(value, 4) : 0;
}

public sealed record FeatureImportanceEntry(string Feature, double AucDrop);
