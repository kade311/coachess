import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../account/premium_screen.dart';
import 'puzzle_solver_screen.dart';

class PuzzlesScreen extends StatefulWidget {
  const PuzzlesScreen({super.key});

  @override
  State<PuzzlesScreen> createState() => _PuzzlesScreenState();
}

class _PuzzlesScreenState extends State<PuzzlesScreen> {
  List<RecommendedPuzzle> _recommendations = [];
  PuzzleStats? _stats;
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([_api.get('/api/recommendations/puzzles', query: {'count': 3}), _api.get('/api/puzzles/stats/me')]);
      setState(() {
        _recommendations = (r[0] as List).map((e) => RecommendedPuzzle.fromJson(e as Json)).toList();
        _stats = PuzzleStats.fromJson(r[1] as Json);
        _error = null;
      });
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _startBatch(PuzzleMode mode, {int? themeId, int? minRating, int? maxRating}) async {
    try {
      final j = await _api.get('/api/puzzles/batch', query: {'mode': mode, 'puzzleThemeId': themeId, 'minRating': minRating, 'maxRating': maxRating, 'count': mode == PuzzleMode.custom ? 10 : 30});
      final puzzles = (j as List).map((e) => Puzzle.fromJson(e as Json)).toList();
      if (!mounted) return;
      if (puzzles.isEmpty) {
        showError(context, ApiException(404, tr('No puzzles match the criteria.')));
        return;
      }
      await Navigator.push(context, MaterialPageRoute(builder: (_) => PuzzleSolverScreen(puzzles: puzzles, mode: mode)));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _daily() async {
    try {
      final p = Puzzle.fromJson(await _api.get('/api/puzzles/daily') as Json);
      if (!mounted) return;
      await Navigator.push(context, MaterialPageRoute(builder: (_) => PuzzleSolverScreen(puzzles: [p], mode: PuzzleMode.daily)));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _custom() async {
    final themes = (await _api.get('/api/puzzle-themes/lookup') as List).map((e) => LookupItem.fromJson(e as Json)).toList();
    if (!mounted) return;
    int? themeId;
    var range = const RangeValues(800, 2000);
    final start = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => Padding(
          padding: const EdgeInsets.all(20),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Text(tr('Custom Puzzles'), style: Theme.of(ctx).textTheme.titleLarge),
              const Spacer(),
              IconButton(onPressed: () => Navigator.pop(ctx, false), icon: const Icon(Icons.close)),
            ]),
            DropdownButtonFormField<int?>(
              isExpanded: true,
              initialValue: themeId,
              decoration: InputDecoration(labelText: tr('Theme')),
              items: [DropdownMenuItem<int?>(value: null, child: Text(tr('All themes'))), for (final t in themes) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
              onChanged: (v) => setLocal(() => themeId = v),
            ),
            const SizedBox(height: 16),
            Text(tr('ELO range: {min} – {max}', {'min': range.start.round(), 'max': range.end.round()})),
            RangeSlider(values: range, min: 400, max: 3000, divisions: 26, onChanged: (v) => setLocal(() => range = v)),
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: Text(tr('Start|verb'))),
          ]),
        ),
      ),
    );
    if (start == true) await _startBatch(PuzzleMode.custom, themeId: themeId, minRating: range.start.round(), maxRating: range.end.round());
  }

  @override
  Widget build(BuildContext context) {
    final stats = _stats;
    return Scaffold(
      appBar: AppBar(title: Text(tr('Chess Puzzles'))),
      body: _error != null
          ? ErrorView(message: _error!.message, onRetry: _load)
          : RefreshIndicator(
              onRefresh: _load,
              child: ListView(padding: const EdgeInsets.all(16), children: [
                if (stats != null)
                  Row(children: [
                    _StatBox(icon: Icons.trending_up, value: '${stats.puzzleRating}', label: tr('Puzzle rating')),
                    _StatBox(icon: Icons.local_fire_department, value: '${stats.currentStreakDays}', label: tr('Daily streak')),
                    _StatBox(icon: Icons.task_alt, value: '${stats.solvedToday}', label: tr('Solved today')),
                    _StatBox(icon: Icons.percent, value: Fmt.percent(stats.overallAccuracy), label: tr('Success rate')),
                  ]),
                if (stats != null && !stats.isPremium)
                  Card(
                    child: ListTile(
                      leading: const Icon(Icons.workspace_premium, color: Colors.amber),
                      title: Text(tr('Free puzzles left today: {n}', {'n': stats.remainingFreeAttemptsToday})),
                      subtitle: Text(tr('Premium gives you unlimited puzzles.')),
                      onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen())),
                    ),
                  ),
                SectionTitle(tr('Personalised recommendations')),
                if (_recommendations.isEmpty && stats == null) const LoadingView(),
                for (final r in _recommendations) RecommendationExplanationCard(recommendation: r, onSolved: _load),
                SectionTitle(tr('Modes')),
                GridView.count(
                  crossAxisCount: 2,
                  shrinkWrap: true,
                  physics: const NeverScrollableScrollPhysics(),
                  childAspectRatio: 1.6,
                  children: [
                    _ModeCard(icon: Icons.tune, title: tr('Custom Puzzles'), subtitle: tr('Theme and difficulty of your choice'), onTap: _custom),
                    _ModeCard(icon: Icons.favorite, title: tr('Puzzle Survival'), subtitle: tr('3 lives, getting harder'), onTap: () => _startBatch(PuzzleMode.survival)),
                    _ModeCard(icon: Icons.timer, title: tr('Puzzle Rush'), subtitle: tr('3 minutes, as many as you can'), onTap: () => _startBatch(PuzzleMode.rush)),
                    _ModeCard(icon: Icons.local_fire_department, title: tr('Daily Streak'), subtitle: tr('Puzzle of the day'), onTap: _daily),
                  ],
                ),
                if (stats != null && stats.themes.isNotEmpty) ...[
                  SectionTitle(tr('Success rate by theme')),
                  for (final t in stats.themes)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 4),
                      child: Row(children: [
                        SizedBox(width: 150, child: Text(t.themeName)),
                        Expanded(child: LinearProgressIndicator(value: t.accuracy / 100, minHeight: 8, borderRadius: BorderRadius.circular(4))),
                        SizedBox(width: 70, child: Text(' ${Fmt.percent(t.accuracy)} (${t.attempts})', style: const TextStyle(fontSize: 12))),
                      ]),
                    ),
                ],
              ]),
            ),
    );
  }
}

class RecommendationExplanationCard extends StatelessWidget {
  const RecommendationExplanationCard({super.key, required this.recommendation, required this.onSolved});

  final RecommendedPuzzle recommendation;
  final Future<void> Function() onSolved;

  @override
  Widget build(BuildContext context) {
    final r = recommendation;
    final p = r.puzzle;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            const Icon(Icons.psychology, color: Colors.deepPurple),
            const SizedBox(width: 8),
            Expanded(child: Text(r.headline, style: const TextStyle(fontWeight: FontWeight.bold))),
          ]),
          const SizedBox(height: 10),
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            SizedBox(width: 120, child: ChessBoardView(fen: p.fen, size: 120, whiteBottom: p.fen.split(' ')[1] == 'w')),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(p.title, style: const TextStyle(fontWeight: FontWeight.w600)),
                Text('${p.themeName} · ELO ${p.rating} · ${p.phase.label}'),
                Text(p.goal, style: const TextStyle(fontSize: 12)),
                const SizedBox(height: 6),
                Text(tr('Chance of success: {p}%', {'p': (r.predictedSuccess * 100).round()}), style: const TextStyle(fontSize: 12)),
                Text(tr('Expected ELO gain: +{g}', {'g': r.expectedRatingGain}), style: const TextStyle(fontSize: 12)),
              ]),
            ),
          ]),
          ExpansionTile(
            tilePadding: EdgeInsets.zero,
            title: Text(tr('Why was this recommended to me?')),
            children: [
              for (final reason in r.reasons)
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 2),
                  child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [const Text('• '), Expanded(child: Text(reason))]),
                ),
              if (r.contributions.isNotEmpty) ...[
                const SizedBox(height: 8),
                Text('${tr('How each factor affects the model estimate')}${r.modelVersion != null ? ' (v${r.modelVersion})' : ''}', style: const TextStyle(fontWeight: FontWeight.w600)),
                for (final c in r.contributions)
                  Padding(
                    padding: const EdgeInsets.symmetric(vertical: 3),
                    child: Row(children: [
                      Expanded(flex: 5, child: Text(c.label, style: const TextStyle(fontSize: 12))),
                      Expanded(
                        flex: 4,
                        child: Align(
                          alignment: c.contribution >= 0 ? Alignment.centerLeft : Alignment.centerRight,
                          child: FractionallySizedBox(
                            widthFactor: (c.contribution.abs() * 3).clamp(0.05, 1.0),
                            child: Container(height: 10, decoration: BoxDecoration(color: c.contribution >= 0 ? Colors.green : Colors.red, borderRadius: BorderRadius.circular(4))),
                          ),
                        ),
                      ),
                      SizedBox(width: 56, child: Text('${c.contribution >= 0 ? '+' : ''}${(c.contribution * 100).toStringAsFixed(0)} p.p.', textAlign: TextAlign.right, style: const TextStyle(fontSize: 11))),
                    ]),
                  ),
              ],
              if (r.isColdStart) DisabledReason(reason: tr('The personalised ML model is not trained yet – a rating-based estimate is used.')),
            ],
          ),
          Align(
            alignment: Alignment.centerRight,
            child: FilledButton(
              onPressed: () async {
                await Navigator.push(context, MaterialPageRoute(builder: (_) => PuzzleSolverScreen(puzzles: [p], mode: PuzzleMode.recommended, recommendationLogId: r.recommendationLogId)));
                await onSolved();
              },
              child: Text(tr('Start|verb')),
            ),
          ),
        ]),
      ),
    );
  }
}

class _StatBox extends StatelessWidget {
  const _StatBox({required this.icon, required this.value, required this.label});

  final IconData icon;
  final String value;
  final String label;

  @override
  Widget build(BuildContext context) => Expanded(
        child: Card(
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 10),
            child: Column(children: [
              Icon(icon, size: 20, color: Theme.of(context).colorScheme.primary),
              Text(value, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16)),
              Text(label, style: const TextStyle(fontSize: 10), textAlign: TextAlign.center),
            ]),
          ),
        ),
      );
}

class _ModeCard extends StatelessWidget {
  const _ModeCard({required this.icon, required this.title, required this.subtitle, required this.onTap});

  final IconData icon;
  final String title;
  final String subtitle;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisAlignment: MainAxisAlignment.center, children: [
              Icon(icon, color: Theme.of(context).colorScheme.primary),
              Text(title, style: const TextStyle(fontWeight: FontWeight.bold)),
              Text(subtitle, style: const TextStyle(fontSize: 12)),
            ]),
          ),
        ),
      );
}
