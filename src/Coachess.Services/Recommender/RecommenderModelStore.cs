using System.Text.Json;
using Coachess.Services.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;

namespace Coachess.Services.Recommender;

public sealed class LoadedModel(int id, int version, ITransformer transformer, IReadOnlyDictionary<string, double> baseline, MLContext ml)
{
    public int Id { get; } = id;
    public int Version { get; } = version;
    public IReadOnlyDictionary<string, double> Baseline { get; } = baseline;

    public IReadOnlyList<float> Predict(IReadOnlyList<PuzzleFeatureRow> rows)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var scored = transformer.Transform(ml.Data.LoadFromEnumerable(rows));
        return ml.Data.CreateEnumerable<PuzzlePrediction>(scored, reuseRowObject: false).Select(p => float.IsFinite(p.Probability) ? p.Probability : 0.5f).ToList();
    }
}

public sealed class RecommenderModelStore(ILogger<RecommenderModelStore> logger)
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly MLContext _ml = new(220334);
    private LoadedModel? _model;
    private DateTime _checkedAt = DateTime.MinValue;

    public async Task<LoadedModel?> GetActiveAsync(CoachessDbContext db, CancellationToken ct = default)
    {
        if (DateTime.UtcNow - _checkedAt < RefreshInterval)
        {
            return _model;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (DateTime.UtcNow - _checkedAt < RefreshInterval)
            {
                return _model;
            }

            var active = await db.RecommenderModels.AsNoTracking().Where(m => m.IsActive).Select(m => new { m.Id, m.Version }).FirstOrDefaultAsync(ct);
            if (active is null)
            {
                _model = null;
            }
            else if (_model?.Id != active.Id)
            {
                var data = await db.RecommenderModels.AsNoTracking().Where(m => m.Id == active.Id)
                    .Select(m => new { m.ModelData, m.FeatureBaselineJson }).SingleAsync(ct);
                using var stream = new MemoryStream(data.ModelData);
                var transformer = _ml.Model.Load(stream, out _);
                var baseline = JsonSerializer.Deserialize<Dictionary<string, double>>(data.FeatureBaselineJson) ?? [];
                _model = new LoadedModel(active.Id, active.Version, transformer, baseline, _ml);
                logger.LogInformation("Loaded recommender model v{Version}", active.Version);
            }

            _checkedAt = DateTime.UtcNow;
            return _model;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Invalidate() => _checkedAt = DateTime.MinValue;
}
