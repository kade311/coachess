import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class ReferenceScreen extends StatefulWidget {
  const ReferenceScreen({super.key});

  @override
  State<ReferenceScreen> createState() => _ReferenceScreenState();
}

class _ReferenceScreenState extends State<ReferenceScreen> {
  static List<(String, String, bool)> get _types => [
    ('countries', tr('Countries'), true),
    ('fide-titles', tr('FIDE titles'), true),
    ('specializations', tr('Coach specializations'), false),
    ('puzzle-themes', tr('Puzzle themes'), true),
    ('content-categories', tr('Content categories'), false),
    ('tournament-formats', tr('Tournament formats'), false),
    ('document-types', tr('Document types'), true),
  ];
  int _selected = 0;

  @override
  Widget build(BuildContext context) => Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        SizedBox(
          width: 260,
          child: Card(
            margin: const EdgeInsets.all(16),
            child: ListView(children: [
              for (var i = 0; i < _types.length; i++)
                ListTile(selected: i == _selected, title: Text(_types[i].$2), onTap: () => setState(() => _selected = i)),
              ListTile(selected: _selected == 7, title: Text(tr('Time controls')), onTap: () => setState(() => _selected = 7)),
              ListTile(selected: _selected == 8, title: Text(tr('Premium plans (price list)')), onTap: () => setState(() => _selected = 8)),
            ]),
          ),
        ),
        Expanded(
          child: switch (_selected) {
            7 => const _TimeControlsPanel(),
            8 => const _PlansPanel(),
            _ => _ReferencePanel(key: ValueKey(_selected), path: _types[_selected].$1, title: _types[_selected].$2, hasCode: _types[_selected].$3),
          },
        ),
      ]);
}

class _ReferencePanel extends StatefulWidget {
  const _ReferencePanel({super.key, required this.path, required this.title, required this.hasCode});

  final String path;
  final String title;
  final bool hasCode;

  @override
  State<_ReferencePanel> createState() => _ReferencePanelState();
}

class _ReferencePanelState extends State<_ReferencePanel> {
  String _search = '';
  int _page = 1;
  PagedResult<ReferenceItem>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/${widget.path}', query: {'search': _search, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, ReferenceItem.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit([ReferenceItem? item]) async {
    final saved = await showDialog<bool>(context: context, builder: (_) => _ReferenceDialog(path: widget.path, title: widget.title, hasCode: widget.hasCode, item: item));
    if (saved == true) await _load();
  }

  Future<void> _delete(ReferenceItem item) async {
    if (!await confirmAction(context, title: tr('Delete entry'), message: tr('Delete "{name}" from "{list}"?', {'name': item.name, 'list': widget.title}), confirmLabel: tr('Delete'), destructive: true)) return;
    try {
      await _api.delete('/api/${widget.path}/${item.id}');
      if (mounted) showSuccess(context, tr('The entry "{name}" was deleted.', {'name': item.name}));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              Text(widget.title, style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(width: 24),
              SearchField(hint: tr('Search'), onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: Text(tr('Add'))),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? EmptyView(message: tr('The list is empty.'))
                      : SingleChildScrollView(
                          child: DataTable(columns: [
                            DataColumn(label: Text(tr('Name'))),
                            if (widget.hasCode) DataColumn(label: Text(tr('Code'))),
                            DataColumn(label: Text(tr('Description'))),
                            DataColumn(label: Text(tr('Times used'))),
                            DataColumn(label: Text(tr('Actions'))),
                          ], rows: [
                            for (final r in _result!.items)
                              DataRow(cells: [
                                DataCell(Text(r.name)),
                                if (widget.hasCode) DataCell(Text(r.code ?? '—')),
                                DataCell(SizedBox(width: 320, child: Text(r.description ?? '—', overflow: TextOverflow.ellipsis))),
                                DataCell(Text('${r.usageCount}')),
                                DataCell(Row(children: [
                                  IconButton(tooltip: tr('Edit'), onPressed: () => _edit(r), icon: const Icon(Icons.edit_outlined)),
                                  IconButton(
                                    tooltip: r.usageCount > 0 ? tr('Cannot delete – {n} other records use this entry', {'n': r.usageCount}) : tr('Delete'),
                                    onPressed: r.usageCount > 0 ? null : () => _delete(r),
                                    icon: const Icon(Icons.delete_outline),
                                  ),
                                ])),
                              ]),
                          ]),
                        ),
            ),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      );
}

class _ReferenceDialog extends StatefulWidget {
  const _ReferenceDialog({required this.path, required this.title, required this.hasCode, this.item});

  final String path;
  final String title;
  final bool hasCode;
  final ReferenceItem? item;

  @override
  State<_ReferenceDialog> createState() => _ReferenceDialogState();
}

class _ReferenceDialogState extends State<_ReferenceDialog> {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: widget.item?.name);
  late final _code = TextEditingController(text: widget.item?.code);
  late final _description = TextEditingController(text: widget.item?.description);
  ApiException? _error;

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final body = {'name': _name.text.trim(), 'code': _code.text.trim().isEmpty ? null : _code.text.trim(), 'description': _description.text.trim().isEmpty ? null : _description.text.trim()};
    try {
      final api = context.read<ApiClient>();
      widget.item == null ? await api.post('/api/${widget.path}', body) : await api.put('/api/${widget.path}/${widget.item!.id}', body);
      if (mounted) {
        showSuccess(context, widget.item == null ? tr('The entry "{name}" was added.', {'name': _name.text.trim()}) : tr('The entry "{name}" was updated.', {'name': _name.text.trim()}));
        Navigator.pop(context, true);
      }
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 460,
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Form(
              key: _form,
              child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                DialogHeader(widget.item == null ? tr('{list} – new entry', {'list': widget.title}) : tr('{list} – edit', {'list': widget.title})),
                TextFormField(controller: _name, decoration: InputDecoration(labelText: tr('Name *'), errorText: _error?.field('Name')), validator: (v) => Validators.length(v, 2, 100, tr('Name'))),
                if (widget.hasCode) ...[
                  const SizedBox(height: 12),
                  TextFormField(controller: _code, decoration: InputDecoration(labelText: tr('Code'), helperText: tr('Short code, e.g. GM or BA'), errorText: _error?.field('Code')), validator: (v) => Validators.optionalMax(v, 20, tr('Code'))),
                ],
                const SizedBox(height: 12),
                TextFormField(controller: _description, maxLines: 3, decoration: InputDecoration(labelText: tr('Description')), validator: (v) => Validators.optionalMax(v, 500, tr('Description'))),
                if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                const SizedBox(height: 16),
                FilledButton(onPressed: _save, child: Text(tr('Save'))),
              ]),
            ),
          ),
        ),
      );
}

class _TimeControlsPanel extends StatefulWidget {
  const _TimeControlsPanel();

  @override
  State<_TimeControlsPanel> createState() => _TimeControlsPanelState();
}

class _TimeControlsPanelState extends State<_TimeControlsPanel> {
  String _search = '';
  int _page = 1;
  PagedResult<TimeControl>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/time-controls', query: {'search': _search, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, TimeControl.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit([TimeControl? item]) async {
    final form = GlobalKey<FormState>();
    final name = TextEditingController(text: item?.name);
    final base = TextEditingController(text: '${item?.baseMinutes ?? 5}');
    final inc = TextEditingController(text: '${item?.incrementSeconds ?? 0}');
    var category = item?.category ?? TimeControlCategory.blitz;
    final saved = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => Dialog(
          child: SizedBox(
            width: 420,
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Form(
                key: form,
                child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  DialogHeader(item == null ? tr('New time control') : tr('Edit time control')),
                  TextFormField(controller: name, decoration: InputDecoration(labelText: tr('Name *'), helperText: tr('e.g. Blitz 3+2')), validator: (v) => Validators.length(v, 2, 50, tr('Name'))),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<TimeControlCategory>(
                    isExpanded: true,
                    initialValue: category,
                    decoration: InputDecoration(labelText: tr('Category *')),
                    items: [for (final c in TimeControlCategory.values) DropdownMenuItem(value: c, child: Text(c.label))],
                    onChanged: (v) => setLocal(() => category = v!),
                  ),
                  const SizedBox(height: 12),
                  Row(children: [
                    Expanded(child: TextFormField(controller: base, decoration: InputDecoration(labelText: tr('Base time (min) *')), validator: (v) => Validators.intRange(v, 1, 180, tr('Base time')))),
                    const SizedBox(width: 12),
                    Expanded(child: TextFormField(controller: inc, decoration: InputDecoration(labelText: tr('Increment (s) *')), validator: (v) => Validators.intRange(v, 0, 60, tr('Increment')))),
                  ]),
                  const SizedBox(height: 16),
                  FilledButton(
                    onPressed: () async {
                      if (!form.currentState!.validate()) return;
                      final body = {'name': name.text.trim(), 'category': category.name, 'baseMinutes': int.parse(base.text), 'incrementSeconds': int.parse(inc.text)};
                      try {
                        item == null ? await _api.post('/api/time-controls', body) : await _api.put('/api/time-controls/${item.id}', body);
                        if (ctx.mounted) Navigator.pop(ctx, true);
                      } on ApiException catch (e) {
                        if (ctx.mounted) showError(ctx, e);
                      }
                    },
                    child: Text(tr('Save')),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
    if (saved == true) {
      if (mounted) showSuccess(context, tr('The time control was saved.'));
      await _load();
    }
  }

  Future<void> _delete(TimeControl t) async {
    if (!await confirmAction(context, title: tr('Delete'), message: tr('Delete the time control "{name}"?', {'name': t.name}), confirmLabel: tr('Delete'), destructive: true)) return;
    try {
      await _api.delete('/api/time-controls/${t.id}');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              Text(tr('Time controls'), style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(width: 24),
              SearchField(onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: Text(tr('Add'))),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : SingleChildScrollView(
                      child: DataTable(columns: [
                        DataColumn(label: Text(tr('Name'))),
                        DataColumn(label: Text(tr('Category'))),
                        DataColumn(label: Text(tr('Time'))),
                        DataColumn(label: Text(tr('Uses'))),
                        DataColumn(label: Text(tr('Actions'))),
                      ], rows: [
                        for (final t in _result!.items)
                          DataRow(cells: [
                            DataCell(Text(t.name)),
                            DataCell(Text(t.category.label)),
                            DataCell(Text('${t.baseMinutes} min + ${t.incrementSeconds} s')),
                            DataCell(Text('${t.usageCount}')),
                            DataCell(Row(children: [
                              IconButton(tooltip: tr('Edit'), onPressed: () => _edit(t), icon: const Icon(Icons.edit_outlined)),
                              IconButton(
                                tooltip: t.usageCount > 0 ? tr('Cannot delete – used in games or tournaments') : tr('Delete'),
                                onPressed: t.usageCount > 0 ? null : () => _delete(t),
                                icon: const Icon(Icons.delete_outline),
                              ),
                            ])),
                          ]),
                      ]),
                    ),
            ),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      );
}

class _PlansPanel extends StatefulWidget {
  const _PlansPanel();

  @override
  State<_PlansPanel> createState() => _PlansPanelState();
}

class _PlansPanelState extends State<_PlansPanel> {
  String _search = '';
  PagedResult<SubscriptionPlan>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/subscription-plans', query: {'search': _search, 'pageSize': 50});
      setState(() => _result = PagedResult.fromJson(j as Json, SubscriptionPlan.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit([SubscriptionPlan? plan]) async {
    final form = GlobalKey<FormState>();
    final name = TextEditingController(text: plan?.name);
    final price = TextEditingController(text: plan == null ? '' : (plan.priceCents / 100).toStringAsFixed(2).replaceAll('.', ','));
    final description = TextEditingController(text: plan?.description);
    var interval = plan?.interval ?? SubscriptionInterval.monthly;
    var active = plan?.isActive ?? true;
    final saved = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => Dialog(
          child: SizedBox(
            width: 460,
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Form(
                key: form,
                child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  DialogHeader(plan == null ? tr('New Premium plan') : tr('Edit plan')),
                  TextFormField(controller: name, decoration: InputDecoration(labelText: tr('Name *')), validator: (v) => Validators.length(v, 2, 50, tr('Name'))),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<SubscriptionInterval>(
                    isExpanded: true,
                    initialValue: interval,
                    decoration: InputDecoration(labelText: tr('Billing interval *')),
                    items: [for (final i in SubscriptionInterval.values) DropdownMenuItem(value: i, child: Text(i.label))],
                    onChanged: (v) => setLocal(() => interval = v!),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(controller: price, decoration: InputDecoration(labelText: tr('Price (EUR) *'), helperText: tr('The server charges this price')), validator: (v) => Validators.money(v, 100, 100000, tr('Price'))),
                  const SizedBox(height: 12),
                  TextFormField(controller: description, maxLines: 3, decoration: InputDecoration(labelText: tr('Benefits description')), validator: (v) => Validators.optionalMax(v, 500, tr('Description'))),
                  SwitchListTile(contentPadding: EdgeInsets.zero, title: Text(tr('Available for purchase')), value: active, onChanged: (v) => setLocal(() => active = v)),
                  FilledButton(
                    onPressed: () async {
                      if (!form.currentState!.validate()) return;
                      final body = {'name': name.text.trim(), 'interval': interval.name, 'priceCents': Fmt.parseMoneyToCents(price.text), 'description': description.text.trim(), 'isActive': active};
                      try {
                        plan == null ? await _api.post('/api/subscription-plans', body) : await _api.put('/api/subscription-plans/${plan.id}', body);
                        if (ctx.mounted) Navigator.pop(ctx, true);
                      } on ApiException catch (e) {
                        if (ctx.mounted) showError(ctx, e);
                      }
                    },
                    child: Text(tr('Save')),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
    if (saved == true) {
      if (mounted) showSuccess(context, tr('The Premium plan was saved.'));
      await _load();
    }
  }

  Future<void> _delete(SubscriptionPlan p) async {
    if (!await confirmAction(context, title: tr('Delete plan'), message: tr('Delete the plan "{name}"?', {'name': p.name}), confirmLabel: tr('Delete'), destructive: true)) return;
    try {
      await _api.delete('/api/subscription-plans/${p.id}');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              Text(tr('Premium plans'), style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(width: 24),
              SearchField(onChanged: (v) {
                _search = v;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: Text(tr('Add'))),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : ListView(children: [
                      for (final p in _result!.items)
                        ListTile(
                          leading: const Icon(Icons.workspace_premium),
                          title: Text('${p.name} – ${Fmt.money(p.priceCents)} / ${p.interval.label.toLowerCase()}'),
                          subtitle: Text('${p.description ?? ''}\n${p.isActive ? tr('Active|masculine') : tr('Inactive|masculine')} · ${tr('{n} subscriptions', {'n': p.usageCount})}'),
                          isThreeLine: true,
                          trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                            IconButton(tooltip: tr('Edit'), onPressed: () => _edit(p), icon: const Icon(Icons.edit_outlined)),
                            IconButton(
                              tooltip: p.usageCount > 0 ? tr('The plan has subscriptions – deactivate it instead of deleting it') : tr('Delete'),
                              onPressed: p.usageCount > 0 ? null : () => _delete(p),
                              icon: const Icon(Icons.delete_outline),
                            ),
                          ]),
                        ),
                    ]),
            ),
          ]),
        ),
      );
}
