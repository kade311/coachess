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
  static const _types = [
    ('countries', 'Države', true),
    ('fide-titles', 'FIDE titule', true),
    ('specializations', 'Specijalizacije trenera', false),
    ('puzzle-themes', 'Motivi zagonetki', true),
    ('content-categories', 'Kategorije sadržaja', false),
    ('tournament-formats', 'Formati turnira', false),
    ('document-types', 'Tipovi dokumenata', true),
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
              ListTile(selected: _selected == 7, title: const Text('Vremenske kontrole'), onTap: () => setState(() => _selected = 7)),
              ListTile(selected: _selected == 8, title: const Text('Premium planovi (cjenovnik)'), onTap: () => setState(() => _selected = 8)),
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
    if (!await confirmAction(context, title: 'Brisanje zapisa', message: 'Obrisati "${item.name}" iz šifarnika "${widget.title}"?', confirmLabel: 'Obriši', destructive: true)) return;
    try {
      await _api.delete('/api/${widget.path}/${item.id}');
      if (mounted) showSuccess(context, 'Zapis "${item.name}" je obrisan.');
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
              SearchField(hint: 'Pretraga', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: const Text('Dodaj')),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Šifarnik je prazan.')
                      : SingleChildScrollView(
                          child: DataTable(columns: [
                            const DataColumn(label: Text('Naziv')),
                            if (widget.hasCode) const DataColumn(label: Text('Kod')),
                            const DataColumn(label: Text('Opis')),
                            const DataColumn(label: Text('Broj korištenja')),
                            const DataColumn(label: Text('Akcije')),
                          ], rows: [
                            for (final r in _result!.items)
                              DataRow(cells: [
                                DataCell(Text(r.name)),
                                if (widget.hasCode) DataCell(Text(r.code ?? '—')),
                                DataCell(SizedBox(width: 320, child: Text(r.description ?? '—', overflow: TextOverflow.ellipsis))),
                                DataCell(Text('${r.usageCount}')),
                                DataCell(Row(children: [
                                  IconButton(tooltip: 'Uredi', onPressed: () => _edit(r), icon: const Icon(Icons.edit_outlined)),
                                  IconButton(
                                    tooltip: r.usageCount > 0 ? 'Brisanje nije moguće – zapis koristi ${r.usageCount} drugih zapisa' : 'Obriši',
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
        showSuccess(context, widget.item == null ? 'Zapis "${_name.text.trim()}" je dodan u šifarnik.' : 'Zapis "${_name.text.trim()}" je izmijenjen.');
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
                DialogHeader(widget.item == null ? '${widget.title} – novi zapis' : '${widget.title} – uređivanje'),
                TextFormField(controller: _name, decoration: InputDecoration(labelText: 'Naziv *', errorText: _error?.field('Name')), validator: (v) => Validators.length(v, 2, 100, 'Naziv')),
                if (widget.hasCode) ...[
                  const SizedBox(height: 12),
                  TextFormField(controller: _code, decoration: InputDecoration(labelText: 'Kod', helperText: 'Kratka oznaka, npr. GM ili BA', errorText: _error?.field('Code')), validator: (v) => Validators.optionalMax(v, 20, 'Kod')),
                ],
                const SizedBox(height: 12),
                TextFormField(controller: _description, maxLines: 3, decoration: const InputDecoration(labelText: 'Opis'), validator: (v) => Validators.optionalMax(v, 500, 'Opis')),
                if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                const SizedBox(height: 16),
                FilledButton(onPressed: _save, child: const Text('Sačuvaj')),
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
                  DialogHeader(item == null ? 'Nova vremenska kontrola' : 'Uređivanje vremenske kontrole'),
                  TextFormField(controller: name, decoration: const InputDecoration(labelText: 'Naziv *', helperText: 'npr. Blitz 3+2'), validator: (v) => Validators.length(v, 2, 50, 'Naziv')),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<TimeControlCategory>(
                    initialValue: category,
                    decoration: const InputDecoration(labelText: 'Kategorija *'),
                    items: [for (final c in TimeControlCategory.values) DropdownMenuItem(value: c, child: Text(c.label))],
                    onChanged: (v) => setLocal(() => category = v!),
                  ),
                  const SizedBox(height: 12),
                  Row(children: [
                    Expanded(child: TextFormField(controller: base, decoration: const InputDecoration(labelText: 'Osnovno vrijeme (min) *'), validator: (v) => Validators.intRange(v, 1, 180, 'Osnovno vrijeme'))),
                    const SizedBox(width: 12),
                    Expanded(child: TextFormField(controller: inc, decoration: const InputDecoration(labelText: 'Inkrement (s) *'), validator: (v) => Validators.intRange(v, 0, 60, 'Inkrement'))),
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
                    child: const Text('Sačuvaj'),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
    if (saved == true) {
      if (mounted) showSuccess(context, 'Vremenska kontrola je sačuvana.');
      await _load();
    }
  }

  Future<void> _delete(TimeControl t) async {
    if (!await confirmAction(context, title: 'Brisanje', message: 'Obrisati vremensku kontrolu "${t.name}"?', confirmLabel: 'Obriši', destructive: true)) return;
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
              Text('Vremenske kontrole', style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(width: 24),
              SearchField(onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: const Text('Dodaj')),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : SingleChildScrollView(
                      child: DataTable(columns: const [
                        DataColumn(label: Text('Naziv')),
                        DataColumn(label: Text('Kategorija')),
                        DataColumn(label: Text('Vrijeme')),
                        DataColumn(label: Text('Korištenja')),
                        DataColumn(label: Text('Akcije')),
                      ], rows: [
                        for (final t in _result!.items)
                          DataRow(cells: [
                            DataCell(Text(t.name)),
                            DataCell(Text(t.category.label)),
                            DataCell(Text('${t.baseMinutes} min + ${t.incrementSeconds} s')),
                            DataCell(Text('${t.usageCount}')),
                            DataCell(Row(children: [
                              IconButton(tooltip: 'Uredi', onPressed: () => _edit(t), icon: const Icon(Icons.edit_outlined)),
                              IconButton(
                                tooltip: t.usageCount > 0 ? 'Brisanje nije moguće – koristi se u partijama ili turnirima' : 'Obriši',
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
                  DialogHeader(plan == null ? 'Novi Premium plan' : 'Uređivanje plana'),
                  TextFormField(controller: name, decoration: const InputDecoration(labelText: 'Naziv *'), validator: (v) => Validators.length(v, 2, 50, 'Naziv')),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<SubscriptionInterval>(
                    initialValue: interval,
                    decoration: const InputDecoration(labelText: 'Interval naplate *'),
                    items: [for (final i in SubscriptionInterval.values) DropdownMenuItem(value: i, child: Text(i.label))],
                    onChanged: (v) => setLocal(() => interval = v!),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(controller: price, decoration: const InputDecoration(labelText: 'Cijena (EUR) *', helperText: 'Server koristi ovu cijenu pri naplati'), validator: (v) => Validators.money(v, 100, 100000, 'Cijena')),
                  const SizedBox(height: 12),
                  TextFormField(controller: description, maxLines: 3, decoration: const InputDecoration(labelText: 'Opis pogodnosti'), validator: (v) => Validators.optionalMax(v, 500, 'Opis')),
                  SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Aktivan u ponudi'), value: active, onChanged: (v) => setLocal(() => active = v)),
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
                    child: const Text('Sačuvaj'),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
    if (saved == true) {
      if (mounted) showSuccess(context, 'Premium plan je sačuvan.');
      await _load();
    }
  }

  Future<void> _delete(SubscriptionPlan p) async {
    if (!await confirmAction(context, title: 'Brisanje plana', message: 'Obrisati plan "${p.name}"?', confirmLabel: 'Obriši', destructive: true)) return;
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
              Text('Premium planovi', style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(width: 24),
              SearchField(onChanged: (v) {
                _search = v;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: () => _edit(), icon: const Icon(Icons.add), label: const Text('Dodaj')),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : ListView(children: [
                      for (final p in _result!.items)
                        ListTile(
                          leading: const Icon(Icons.workspace_premium),
                          title: Text('${p.name} – ${Fmt.money(p.priceCents)} / ${p.interval.label.toLowerCase()}'),
                          subtitle: Text('${p.description ?? ''}\n${p.isActive ? 'Aktivan' : 'Neaktivan'} · ${p.usageCount} pretplata'),
                          isThreeLine: true,
                          trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                            IconButton(tooltip: 'Uredi', onPressed: () => _edit(p), icon: const Icon(Icons.edit_outlined)),
                            IconButton(
                              tooltip: p.usageCount > 0 ? 'Plan ima pretplate – deaktivirajte ga umjesto brisanja' : 'Obriši',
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
