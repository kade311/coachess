import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class RecommenderScreen extends StatefulWidget {
  const RecommenderScreen({super.key});

  @override
  State<RecommenderScreen> createState() => _RecommenderScreenState();
}

class _RecommenderScreenState extends State<RecommenderScreen> {
  PagedResult<RecommenderModel>? _models;
  RecommenderStats? _stats;
  RecommenderModel? _selected;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([_api.get('/api/recommender/models', query: {'pageSize': 20}), _api.get('/api/recommender/stats')]);
      setState(() {
        _models = PagedResult.fromJson(r[0] as Json, RecommenderModel.fromJson);
        _stats = RecommenderStats.fromJson(r[1] as Json);
        _selected = _models!.items.where((m) => m.id == _selected?.id).firstOrNull ?? _models!.items.where((m) => m.isActive).firstOrNull ?? _models!.items.firstOrNull;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _train() async {
    if (!await confirmAction(context, title: tr('Model training'), message: tr('Ask the Worker service to train a new ML model version on the current data? The model is activated automatically if it beats the active one.'), confirmLabel: tr('Start training'))) return;
    try {
      await _api.post('/api/recommender/train');
      if (mounted) showSuccess(context, tr('The request was sent. You will get a notification when training finishes.'));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _activate(RecommenderModel m) async {
    if (!await confirmAction(context, title: tr('Activate model'), message: tr('Activate model v{version} (AUC {auc}) for all recommendations?', {'version': m.version, 'auc': m.auc.toStringAsFixed(3)}), confirmLabel: tr('Activate'))) return;
    try {
      await _api.post('/api/recommender/models/${m.id}/activate');
      if (mounted) showSuccess(context, tr('Model v{version} is active.', {'version': m.version}));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final stats = _stats;
    return ListView(padding: const EdgeInsets.all(16), children: [
      if (stats != null)
        Row(children: [
          Expanded(child: KpiCard(icon: Icons.recommend, label: tr('Recommendations shown (30 days)'), value: '${stats.shown}')),
          Expanded(child: KpiCard(icon: Icons.touch_app, label: tr('Accepted / rate'), value: '${stats.attempted} / ${Fmt.percent(stats.acceptanceRate, digits: 1)}', color: Colors.indigo)),
          Expanded(child: KpiCard(icon: Icons.task_alt, label: tr('Success rate of recommended'), value: Fmt.percent(stats.solveRateOfRecommended, digits: 1), color: Colors.green)),
          Expanded(child: KpiCard(icon: Icons.shuffle, label: tr('Success rate of other puzzles'), value: Fmt.percent(stats.solveRateOfOther, digits: 1), color: Colors.orange)),
        ]),
      const SizedBox(height: 12),
      Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Text(tr('ML model versions (ML.NET, binary classification of a successful solve)'), style: Theme.of(context).textTheme.titleMedium),
              const Spacer(),
              FilledButton.icon(onPressed: _train, icon: const Icon(Icons.model_training), label: Text(tr('Train a new model'))),
            ]),
            const SizedBox(height: 8),
            if (_models == null)
              const LoadingView()
            else if (_models!.items.isEmpty)
              EmptyView(message: tr('No trained models yet. The Worker service trains the first model automatically after it starts.'))
            else
              DataTable(showCheckboxColumn: false, columns: [
                DataColumn(label: Text(tr('Version'))),
                DataColumn(label: Text(tr('Algorithm'))),
                DataColumn(label: Text(tr('Trained'))),
                DataColumn(label: Text(tr('Samples (train/test)'))),
                DataColumn(label: Text('AUC')),
                DataColumn(label: Text('Baseline AUC')),
                DataColumn(label: Text('F1 / Accuracy')),
                DataColumn(label: Text('LogLoss')),
                DataColumn(label: Text(tr('Status'))),
              ], rows: [
                for (final m in _models!.items)
                  DataRow(selected: _selected?.id == m.id, onSelectChanged: (_) => setState(() => _selected = m), cells: [
                    DataCell(Text('v${m.version}')),
                    DataCell(Text(m.algorithm)),
                    DataCell(Text(Fmt.dateTime(m.trainedAt))),
                    DataCell(Text('${m.trainingSamples} / ${m.testSamples}')),
                    DataCell(Text(m.auc.toStringAsFixed(3), style: const TextStyle(fontWeight: FontWeight.bold))),
                    DataCell(Text(m.baselineAuc.toStringAsFixed(3))),
                    DataCell(Text('${m.f1Score.toStringAsFixed(3)} / ${m.accuracy.toStringAsFixed(3)}')),
                    DataCell(Text(m.logLoss.toStringAsFixed(3))),
                    DataCell(m.isActive
                        ? Chip(label: Text(tr('Active|masculine')), avatar: Icon(Icons.check, size: 16))
                        : TextButton(onPressed: () => _activate(m), child: Text(tr('Activate')))),
                  ]),
              ]),
          ]),
        ),
      ),
      if (_selected != null)
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(tr('Global feature importance – model v{version} (Permutation Feature Importance, AUC drop)', {'version': _selected!.version}), style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 12),
              ..._importanceBars(_selected!),
            ]),
          ),
        ),
    ]);
  }

  List<Widget> _importanceBars(RecommenderModel m) {
    final max = m.featureImportance.fold<double>(0.0001, (a, f) => f.aucDrop > a ? f.aucDrop : a);
    return [
      for (final f in m.featureImportance)
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 3),
          child: Row(children: [
            SizedBox(width: 320, child: Text(f.label)),
            Expanded(
              child: LinearProgressIndicator(value: (f.aucDrop / max).clamp(0, 1), minHeight: 12, borderRadius: BorderRadius.circular(6)),
            ),
            SizedBox(width: 80, child: Text(f.aucDrop.toStringAsFixed(4), textAlign: TextAlign.right)),
          ]),
        ),
    ];
  }
}
