import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class ContentScreen extends StatefulWidget {
  const ContentScreen({super.key});

  @override
  State<ContentScreen> createState() => _ContentScreenState();
}

class _ContentScreenState extends State<ContentScreen> {
  ContentStats? _stats;
  List<LookupItem> _themes = [];
  List<LookupItem> _categories = [];

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final r = await Future.wait([api.get('/api/dashboard/content-stats'), api.get('/api/puzzle-themes/lookup'), api.get('/api/content-categories/lookup')]);
      setState(() {
        _stats = ContentStats.fromJson(r[0] as Json);
        _themes = (r[1] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _categories = (r[2] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_stats == null) return const LoadingView();
    final s = _stats!;
    return DefaultTabController(
      length: 3,
      child: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
          child: Row(children: [
            Expanded(child: KpiCard(icon: Icons.extension, label: 'Aktivne zagonetke', value: '${s.activePuzzles}')),
            Expanded(child: KpiCard(icon: Icons.task_alt, label: 'Pokušaji (30 dana) / uspješnost', value: '${s.totalAttempts30Days} / ${Fmt.percent(s.averageSuccessRate, digits: 1)}', color: Colors.teal)),
            Expanded(child: KpiCard(icon: Icons.ondemand_video, label: 'Aktivni video vodiči', value: '${s.activeVideos}', color: Colors.indigo)),
            Expanded(child: KpiCard(icon: Icons.menu_book, label: 'Kursevi / završene lekcije (30 d.)', value: '${s.activeCourses} / ${s.lessonCompletions30Days}', color: Colors.orange)),
          ]),
        ),
        const TabBar(tabs: [Tab(text: 'Zagonetke'), Tab(text: 'Video vodiči'), Tab(text: 'Kursevi i lekcije')]),
        Expanded(
          child: TabBarView(children: [
            _PuzzlesTab(themes: _themes, onChanged: _load),
            _VideosTab(themes: _themes, categories: _categories),
            _CoursesTab(themes: _themes, categories: _categories),
          ]),
        ),
      ]),
    );
  }
}

class _PuzzlesTab extends StatefulWidget {
  const _PuzzlesTab({required this.themes, required this.onChanged});

  final List<LookupItem> themes;
  final VoidCallback onChanged;

  @override
  State<_PuzzlesTab> createState() => _PuzzlesTabState();
}

class _PuzzlesTabState extends State<_PuzzlesTab> {
  String _search = '';
  int? _themeId;
  bool? _active;
  int _page = 1;
  PagedResult<Puzzle>? _result;
  Puzzle? _editing;
  int _formVersion = 0;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/puzzles', query: {'search': _search, 'puzzleThemeId': _themeId, 'isActive': _active, 'page': _page, 'pageSize': 12});
      setState(() => _result = PagedResult.fromJson(j as Json, Puzzle.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit(Puzzle p) async {
    try {
      final j = await _api.get('/api/puzzles/${p.id}');
      setState(() {
        _editing = Puzzle.fromJson(j as Json);
        _formVersion++;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _delete(Puzzle p) async {
    if (!await confirmAction(context, title: 'Uklanjanje zagonetke', message: 'Trajno ukloniti zagonetku "${p.title}"?', confirmLabel: 'Ukloni', destructive: true)) return;
    try {
      await _api.delete('/api/puzzles/${p.id}');
      if (mounted) showSuccess(context, 'Zagonetka je uklonjena.');
      await _load();
      widget.onChanged();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Expanded(
        child: Card(
          margin: const EdgeInsets.all(16),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(children: [
              Wrap(spacing: 12, runSpacing: 12, children: [
                SearchField(hint: 'Pretraga zagonetki', onChanged: (v) {
                  _search = v;
                  _page = 1;
                  _load();
                }),
                DropdownFilter<int>(label: 'Motiv', value: _themeId, items: {null: 'Svi motivi', for (final t in widget.themes) t.id: t.name}, onChanged: (v) {
                  _themeId = v;
                  _page = 1;
                  _load();
                }),
                DropdownFilter<bool>(label: 'Status', width: 150, value: _active, items: const {null: 'Svi', true: 'Aktivne', false: 'Neaktivne'}, onChanged: (v) {
                  _active = v;
                  _page = 1;
                  _load();
                }),
              ]),
              const SizedBox(height: 8),
              Expanded(
                child: _result == null
                    ? const LoadingView()
                    : _result!.items.isEmpty
                        ? const EmptyView(message: 'Nema zagonetki za zadane filtere.')
                        : SingleChildScrollView(
                            child: DataTable(columnSpacing: 20, columns: const [
                              DataColumn(label: Text('Pozicija')),
                              DataColumn(label: Text('Naziv / motiv')),
                              DataColumn(label: Text('ELO')),
                              DataColumn(label: Text('Uspješnost')),
                              DataColumn(label: Text('Status')),
                              DataColumn(label: Text('Akcije')),
                            ], rows: [
                              for (final p in _result!.items)
                                DataRow(selected: _editing?.id == p.id, cells: [
                                  DataCell(SizedBox(width: 44, height: 44, child: ChessBoardView(fen: p.fen, size: 44))),
                                  DataCell(Text('${p.title}\n${p.themeName}${p.clubName != null ? ' · ${p.clubName}' : ''}', style: const TextStyle(fontSize: 12))),
                                  DataCell(Text('${p.rating}')),
                                  DataCell(Text('${Fmt.percent(p.successRate)} (${p.attemptCount})')),
                                  DataCell(Text(p.isActive ? 'Aktivna' : 'Neaktivna')),
                                  DataCell(Row(children: [
                                    IconButton(tooltip: 'Uredi', onPressed: () => _edit(p), icon: const Icon(Icons.edit_outlined)),
                                    IconButton(
                                      tooltip: p.attemptCount > 0 ? 'Zagonetka ima pokušaje koji se koriste za treniranje modela – deaktivirajte je umjesto brisanja' : 'Ukloni',
                                      onPressed: p.attemptCount > 0 ? null : () => _delete(p),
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
        ),
      ),
      SizedBox(
        width: 460,
        child: Card(
          margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: _PuzzleForm(
              key: ValueKey(_formVersion),
              themes: widget.themes,
              existing: _editing,
              onCancelEdit: () => setState(() {
                _editing = null;
                _formVersion++;
              }),
              onSaved: () {
                setState(() {
                  _editing = null;
                  _formVersion++;
                });
                _load();
                widget.onChanged();
              },
            ),
          ),
        ),
      ),
    ]);
  }
}

class _PuzzleForm extends StatefulWidget {
  const _PuzzleForm({super.key, required this.themes, required this.existing, required this.onSaved, required this.onCancelEdit});

  final List<LookupItem> themes;
  final Puzzle? existing;
  final VoidCallback onSaved;
  final VoidCallback onCancelEdit;

  @override
  State<_PuzzleForm> createState() => _PuzzleFormState();
}

class _PuzzleFormState extends State<_PuzzleForm> {
  final _form = GlobalKey<FormState>();
  final _title = TextEditingController();
  final _fen = TextEditingController(text: '6k1/5ppp/8/8/8/8/5PPP/3R2K1 w - - 0 1');
  final _solution = TextEditingController(text: 'd1d8');
  final _rating = TextEditingController(text: '1200');
  final _goal = TextEditingController(text: 'Bijeli na potezu matira u jednom potezu.');
  int? _themeId;
  GamePhase _phase = GamePhase.middlegame;
  WeaknessTarget _target = WeaknessTarget.tactics;
  bool _active = true;
  bool _busy = false;
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    final p = widget.existing;
    if (p != null) {
      _title.text = p.title;
      _fen.text = p.fen;
      _solution.text = p.solutionMoves.join(' ');
      _rating.text = '${p.rating}';
      _goal.text = p.goal;
      _themeId = p.puzzleThemeId;
      _phase = p.phase;
      _target = p.targetWeakness;
      _active = p.isActive;
    }
  }

  String? _validateSolution(String? value) {
    final moves = (value ?? '').trim().split(RegExp(r'\s+')).where((m) => m.isNotEmpty).toList();
    if (moves.isEmpty) return 'Unesite rješenje kao UCI poteze, npr. d1d8.';
    if (!isValidFen(_fen.text.trim())) return null;
    var position = ChessPosition.fromFen(_fen.text.trim());
    for (var i = 0; i < moves.length; i++) {
      final move = position.findMove(moves[i]);
      if (move == null) return 'Potez ${i + 1} (${moves[i]}) nije legalan u ovoj poziciji.';
      position = position.play(move);
    }
    return moves.length.isEven ? 'Rješenje mora imati neparan broj poteza (igrač, odgovor, igrač...).' : null;
  }

  Future<void> _save() async {
    setState(() => _error = null);
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final request = {
      'title': _title.text.trim(),
      'fen': _fen.text.trim(),
      'solutionMoves': _solution.text.trim().split(RegExp(r'\s+')).join(' '),
      'rating': int.parse(_rating.text.trim()),
      'puzzleThemeId': _themeId,
      'phase': _phase.name,
      'targetWeakness': _target.name,
      'goal': _goal.text.trim(),
      'isActive': _active,
    };
    try {
      final api = context.read<ApiClient>();
      if (widget.existing == null) {
        await api.post('/api/puzzles', request);
      } else {
        await api.put('/api/puzzles/${widget.existing!.id}', request);
      }
      if (mounted) showSuccess(context, widget.existing == null ? 'Zagonetka "${_title.text.trim()}" je objavljena.' : 'Izmjene zagonetke su sačuvane.');
      widget.onSaved();
    } on ApiException catch (e) {
      setState(() => _error = e);
      if (mounted && e.fieldErrors.isEmpty) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final fenValid = isValidFen(_fen.text.trim());
    return Form(
      key: _form,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Row(children: [
          Expanded(child: Text(widget.existing == null ? 'Nova taktička zagonetka' : 'Uređivanje zagonetke', style: Theme.of(context).textTheme.titleMedium)),
          if (widget.existing != null) IconButton(tooltip: 'Zatvori uređivanje', onPressed: widget.onCancelEdit, icon: const Icon(Icons.close)),
        ]),
        const SizedBox(height: 12),
        Center(child: SizedBox(width: 240, child: ChessBoardView(fen: _fen.text.trim(), size: 240))),
        if (!fenValid) Text('FEN nije ispravan – provjerite zapis pozicije.', style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
        const SizedBox(height: 12),
        TextFormField(controller: _title, decoration: InputDecoration(labelText: 'Naziv *', errorText: _error?.field('Title')), validator: (v) => Validators.length(v, 3, 120, 'Naziv')),
        const SizedBox(height: 12),
        TextFormField(
          controller: _fen,
          decoration: InputDecoration(labelText: 'FEN pozicija *', helperText: 'npr. 6k1/5ppp/8/8/8/8/5PPP/3R2K1 w - - 0 1', errorText: _error?.field('Fen')),
          onChanged: (_) => setState(() {}),
          validator: (v) => isValidFen(v?.trim() ?? '') ? null : 'Unesite ispravan FEN sa oba kralja (6 polja odvojenih razmakom).',
        ),
        const SizedBox(height: 12),
        TextFormField(
          controller: _solution,
          decoration: InputDecoration(labelText: 'Rješenje (UCI potezi) *', helperText: 'Potezi odvojeni razmakom, npr. e2e4 e7e5 g1f3', errorText: _error?.field('SolutionMoves')),
          validator: _validateSolution,
        ),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(
            child: DropdownButtonFormField<int>(
              initialValue: _themeId,
              decoration: const InputDecoration(labelText: 'Motiv *'),
              items: [for (final t in widget.themes) DropdownMenuItem(value: t.id, child: Text(t.name))],
              onChanged: (v) => setState(() => _themeId = v),
              validator: (v) => v == null ? 'Odaberite motiv.' : null,
            ),
          ),
          const SizedBox(width: 12),
          SizedBox(width: 120, child: TextFormField(controller: _rating, decoration: const InputDecoration(labelText: 'ELO težina *'), validator: (v) => Validators.intRange(v, 400, 3000, 'ELO težina'))),
        ]),
        const SizedBox(height: 12),
        DropdownButtonFormField<GamePhase>(
          initialValue: _phase,
          decoration: const InputDecoration(labelText: 'Faza igre *'),
          items: [for (final p in GamePhase.values) DropdownMenuItem(value: p, child: Text(p.label))],
          onChanged: (v) => setState(() => _phase = v!),
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<WeaknessTarget>(
          initialValue: _target,
          decoration: const InputDecoration(labelText: 'Oznaka za sistem preporuke *', helperText: 'Ciljni profil slabosti korisnika (npr. slaba preciznost u završnicama)'),
          items: [for (final t in WeaknessTarget.values) DropdownMenuItem(value: t, child: Text('Target: ${t.label}'))],
          onChanged: (v) => setState(() => _target = v!),
        ),
        const SizedBox(height: 12),
        TextFormField(controller: _goal, decoration: const InputDecoration(labelText: 'Cilj zadatka *'), validator: (v) => Validators.length(v, 5, 200, 'Cilj')),
        SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Aktivna (vidljiva korisnicima)'), value: _active, onChanged: (v) => setState(() => _active = v)),
        FilledButton(onPressed: _busy ? null : _save, child: Text(widget.existing == null ? 'Objavi zagonetku' : 'Sačuvaj izmjene')),
      ]),
    );
  }
}

class _VideosTab extends StatefulWidget {
  const _VideosTab({required this.themes, required this.categories});

  final List<LookupItem> themes;
  final List<LookupItem> categories;

  @override
  State<_VideosTab> createState() => _VideosTabState();
}

class _VideosTabState extends State<_VideosTab> {
  String _search = '';
  int? _categoryId;
  int _page = 1;
  PagedResult<VideoGuide>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/video-guides', query: {'search': _search, 'contentCategoryId': _categoryId, 'includeInactive': true, 'page': _page, 'pageSize': 10});
      setState(() => _result = PagedResult.fromJson(j as Json, VideoGuide.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _open([VideoGuide? existing]) async {
    final saved = await showDialog<bool>(context: context, builder: (_) => _VideoDialog(existing: existing, themes: widget.themes, categories: widget.categories));
    if (saved == true) await _load();
  }

  Future<void> _delete(VideoGuide v) async {
    if (!await confirmAction(context, title: 'Brisanje videa', message: 'Trajno obrisati video "${v.title}"?', confirmLabel: 'Obriši', destructive: true)) return;
    try {
      await _api.delete('/api/video-guides/${v.id}');
      if (mounted) showSuccess(context, 'Video je obrisan.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.all(16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              SearchField(hint: 'Pretraga videa', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(width: 12),
              DropdownFilter<int>(label: 'Kategorija', value: _categoryId, items: {null: 'Sve', for (final c in widget.categories) c.id: c.name}, onChanged: (v) {
                _categoryId = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(
                onPressed: widget.categories.isEmpty ? null : () => _open(),
                icon: const Icon(Icons.add),
                label: const Text('Novi video'),
              ),
            ]),
            if (widget.categories.isEmpty) const DisabledReason(reason: 'Dodavanje nije moguće dok u šifarniku ne postoji barem jedna kategorija sadržaja.'),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema video vodiča.')
                      : ListView(children: [
                          for (final v in _result!.items)
                            ListTile(
                              leading: AuthImage(fileId: v.thumbnailFileId, width: 96, height: 54),
                              title: Text(v.title),
                              subtitle: Text('${v.categoryName} · ${v.authorName} · ${v.durationMinutes} min · ${v.viewCount} pregleda${v.puzzleThemeName != null ? ' · motiv: ${v.puzzleThemeName}' : ''}'),
                              trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                if (v.isPremium) const Chip(label: Text('Premium')),
                                const SizedBox(width: 8),
                                Text(v.isActive ? 'Aktivan' : 'Neaktivan'),
                                IconButton(tooltip: 'Uredi', onPressed: () => _open(v), icon: const Icon(Icons.edit_outlined)),
                                IconButton(tooltip: 'Obriši', onPressed: () => _delete(v), icon: const Icon(Icons.delete_outline)),
                              ]),
                            ),
                        ]),
            ),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      );
}

class _VideoDialog extends StatefulWidget {
  const _VideoDialog({this.existing, required this.themes, required this.categories});

  final VideoGuide? existing;
  final List<LookupItem> themes;
  final List<LookupItem> categories;

  @override
  State<_VideoDialog> createState() => _VideoDialogState();
}

class _VideoDialogState extends State<_VideoDialog> {
  final _form = GlobalKey<FormState>();
  late final _title = TextEditingController(text: widget.existing?.title);
  late final _description = TextEditingController(text: widget.existing?.description);
  late final _url = TextEditingController(text: widget.existing?.videoUrl);
  late final _minutes = TextEditingController(text: '${widget.existing?.durationMinutes ?? 15}');
  late int? _categoryId = widget.existing?.contentCategoryId;
  late int? _themeId = widget.existing?.puzzleThemeId;
  late GamePhase? _phase = widget.existing?.phase;
  late bool _premium = widget.existing?.isPremium ?? false;
  late bool _active = widget.existing?.isActive ?? true;
  late int? _thumbnailId = widget.existing?.thumbnailFileId;
  ApiException? _error;
  bool _busy = false;

  Future<void> _upload() async {
    final picked = await pickImage();
    if (picked == null || !mounted) return;
    try {
      final j = await context.read<ApiClient>().upload('/api/files', picked.bytes, picked.name, picked.contentType, {'category': 'Thumbnail'});
      setState(() => _thumbnailId = UploadedFile.fromJson(j as Json).id);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final body = {
      'title': _title.text.trim(),
      'description': _description.text.trim().isEmpty ? null : _description.text.trim(),
      'contentCategoryId': _categoryId,
      'videoUrl': _url.text.trim(),
      'durationMinutes': int.parse(_minutes.text.trim()),
      'isPremium': _premium,
      'puzzleThemeId': _themeId,
      'phase': _phase?.name,
      'isActive': _active,
      'thumbnailFileId': _thumbnailId,
    };
    try {
      final api = context.read<ApiClient>();
      widget.existing == null ? await api.post('/api/video-guides', body) : await api.put('/api/video-guides/${widget.existing!.id}', body);
      if (mounted) {
        showSuccess(context, widget.existing == null ? 'Video "${_title.text.trim()}" je dodan.' : 'Izmjene videa su sačuvane.');
        Navigator.pop(context, true);
      }
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 560,
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Form(
              key: _form,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                DialogHeader(widget.existing == null ? 'Novi video vodič' : 'Uređivanje videa'),
                TextFormField(controller: _title, decoration: InputDecoration(labelText: 'Naslov *', errorText: _error?.field('Title')), validator: (v) => Validators.length(v, 3, 150, 'Naslov')),
                const SizedBox(height: 12),
                TextFormField(controller: _description, maxLines: 3, decoration: const InputDecoration(labelText: 'Opis'), validator: (v) => Validators.optionalMax(v, 2000, 'Opis')),
                const SizedBox(height: 12),
                TextFormField(
                  controller: _url,
                  decoration: InputDecoration(labelText: 'URL videa *', helperText: 'Format: https://...', errorText: _error?.field('VideoUrl')),
                  validator: (v) => Uri.tryParse(v?.trim() ?? '')?.hasScheme == true && (v!.startsWith('http://') || v.startsWith('https://')) ? null : 'Unesite ispravan URL u formatu https://...',
                ),
                const SizedBox(height: 12),
                Row(children: [
                  Expanded(
                    child: DropdownButtonFormField<int>(
                      initialValue: _categoryId,
                      decoration: const InputDecoration(labelText: 'Kategorija *'),
                      items: [for (final c in widget.categories) DropdownMenuItem(value: c.id, child: Text(c.name))],
                      onChanged: (v) => setState(() => _categoryId = v),
                      validator: (v) => v == null ? 'Odaberite kategoriju.' : null,
                    ),
                  ),
                  const SizedBox(width: 12),
                  SizedBox(width: 140, child: TextFormField(controller: _minutes, decoration: const InputDecoration(labelText: 'Trajanje (min) *'), validator: (v) => Validators.intRange(v, 1, 600, 'Trajanje'))),
                ]),
                const SizedBox(height: 12),
                Row(children: [
                  Expanded(
                    child: DropdownButtonFormField<int?>(
                      initialValue: _themeId,
                      decoration: const InputDecoration(labelText: 'Motiv (za preporuke)'),
                      items: [const DropdownMenuItem<int?>(value: null, child: Text('Bez motiva')), for (final t in widget.themes) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
                      onChanged: (v) => setState(() => _themeId = v),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: DropdownButtonFormField<GamePhase?>(
                      initialValue: _phase,
                      decoration: const InputDecoration(labelText: 'Faza igre'),
                      items: [const DropdownMenuItem<GamePhase?>(value: null, child: Text('Bez faze')), for (final p in GamePhase.values) DropdownMenuItem<GamePhase?>(value: p, child: Text(p.label))],
                      onChanged: (v) => setState(() => _phase = v),
                    ),
                  ),
                ]),
                CheckboxListTile(contentPadding: EdgeInsets.zero, title: const Text('Premium sadržaj'), value: _premium, onChanged: (v) => setState(() => _premium = v!)),
                SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Aktivan'), value: _active, onChanged: (v) => setState(() => _active = v)),
                Row(children: [
                  AuthImage(fileId: _thumbnailId, width: 128, height: 72),
                  const SizedBox(width: 12),
                  OutlinedButton.icon(onPressed: _upload, icon: const Icon(Icons.upload), label: const Text('Naslovna slika')),
                ]),
                if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                const SizedBox(height: 16),
                FilledButton(onPressed: _busy ? null : _save, child: const Text('Sačuvaj')),
              ]),
            ),
          ),
        ),
      );
}

class _CoursesTab extends StatefulWidget {
  const _CoursesTab({required this.themes, required this.categories});

  final List<LookupItem> themes;
  final List<LookupItem> categories;

  @override
  State<_CoursesTab> createState() => _CoursesTabState();
}

class _CoursesTabState extends State<_CoursesTab> {
  String _search = '';
  int _page = 1;
  PagedResult<Course>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/courses', query: {'search': _search, 'includeInactive': true, 'page': _page, 'pageSize': 10});
      setState(() => _result = PagedResult.fromJson(j as Json, Course.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _open([Course? existing]) async {
    final saved = await showDialog<bool>(context: context, builder: (_) => _CourseDialog(existing: existing, themes: widget.themes, categories: widget.categories));
    if (saved == true) await _load();
  }

  Future<void> _delete(Course c) async {
    if (!await confirmAction(context, title: 'Brisanje kursa', message: 'Trajno obrisati kurs "${c.title}" i sve njegove lekcije?', confirmLabel: 'Obriši', destructive: true)) return;
    try {
      await _api.delete('/api/courses/${c.id}');
      if (mounted) showSuccess(context, 'Kurs je obrisan.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.all(16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              SearchField(hint: 'Pretraga kurseva', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const Spacer(),
              FilledButton.icon(onPressed: widget.categories.isEmpty ? null : () => _open(), icon: const Icon(Icons.add), label: const Text('Novi kurs')),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema kurseva.')
                      : ListView(children: [
                          for (final c in _result!.items)
                            ListTile(
                              leading: AuthImage(fileId: c.imageFileId, width: 96, height: 54),
                              title: Text(c.title),
                              subtitle: Text('${c.categoryName} · ${c.level.label} · ${c.lessonCount} lekcija · ${c.authorName}'),
                              trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                if (c.isPremium) const Chip(label: Text('Premium')),
                                const SizedBox(width: 8),
                                Text(c.isActive ? 'Aktivan' : 'Neaktivan'),
                                IconButton(tooltip: 'Lekcije', onPressed: () => showDialog(context: context, builder: (_) => _LessonsDialog(courseId: c.id, title: c.title)).then((_) => _load()), icon: const Icon(Icons.list_alt)),
                                IconButton(tooltip: 'Uredi', onPressed: () => _open(c), icon: const Icon(Icons.edit_outlined)),
                                IconButton(tooltip: 'Obriši', onPressed: () => _delete(c), icon: const Icon(Icons.delete_outline)),
                              ]),
                            ),
                        ]),
            ),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      );
}

class _CourseDialog extends StatefulWidget {
  const _CourseDialog({this.existing, required this.themes, required this.categories});

  final Course? existing;
  final List<LookupItem> themes;
  final List<LookupItem> categories;

  @override
  State<_CourseDialog> createState() => _CourseDialogState();
}

class _CourseDialogState extends State<_CourseDialog> {
  final _form = GlobalKey<FormState>();
  late final _title = TextEditingController(text: widget.existing?.title);
  late final _description = TextEditingController(text: widget.existing?.description);
  late int? _categoryId = widget.existing?.contentCategoryId;
  late int? _themeId = widget.existing?.puzzleThemeId;
  late GamePhase? _phase = widget.existing?.phase;
  late DifficultyLevel _level = widget.existing?.level ?? DifficultyLevel.beginner;
  late bool _premium = widget.existing?.isPremium ?? false;
  late bool _active = widget.existing?.isActive ?? true;
  late int? _imageId = widget.existing?.imageFileId;
  ApiException? _error;
  bool _busy = false;

  Future<void> _upload() async {
    final picked = await pickImage();
    if (picked == null || !mounted) return;
    try {
      final j = await context.read<ApiClient>().upload('/api/files', picked.bytes, picked.name, picked.contentType, {'category': 'CourseImage'});
      setState(() => _imageId = UploadedFile.fromJson(j as Json).id);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final body = {
      'title': _title.text.trim(),
      'description': _description.text.trim().isEmpty ? null : _description.text.trim(),
      'contentCategoryId': _categoryId,
      'level': _level.name,
      'isPremium': _premium,
      'puzzleThemeId': _themeId,
      'phase': _phase?.name,
      'isActive': _active,
      'imageFileId': _imageId,
    };
    try {
      final api = context.read<ApiClient>();
      widget.existing == null ? await api.post('/api/courses', body) : await api.put('/api/courses/${widget.existing!.id}', body);
      if (mounted) {
        showSuccess(context, widget.existing == null ? 'Kurs "${_title.text.trim()}" je kreiran. Dodajte mu lekcije.' : 'Izmjene kursa su sačuvane.');
        Navigator.pop(context, true);
      }
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 560,
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Form(
              key: _form,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                DialogHeader(widget.existing == null ? 'Novi kurs' : 'Uređivanje kursa'),
                TextFormField(controller: _title, decoration: InputDecoration(labelText: 'Naslov *', errorText: _error?.field('Title')), validator: (v) => Validators.length(v, 3, 150, 'Naslov')),
                const SizedBox(height: 12),
                TextFormField(controller: _description, maxLines: 3, decoration: const InputDecoration(labelText: 'Opis'), validator: (v) => Validators.optionalMax(v, 2000, 'Opis')),
                const SizedBox(height: 12),
                Row(children: [
                  Expanded(
                    child: DropdownButtonFormField<int>(
                      initialValue: _categoryId,
                      decoration: const InputDecoration(labelText: 'Kategorija *'),
                      items: [for (final c in widget.categories) DropdownMenuItem(value: c.id, child: Text(c.name))],
                      onChanged: (v) => setState(() => _categoryId = v),
                      validator: (v) => v == null ? 'Odaberite kategoriju.' : null,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: DropdownButtonFormField<DifficultyLevel>(
                      initialValue: _level,
                      decoration: const InputDecoration(labelText: 'Nivo *'),
                      items: [for (final l in DifficultyLevel.values) DropdownMenuItem(value: l, child: Text(l.label))],
                      onChanged: (v) => setState(() => _level = v!),
                    ),
                  ),
                ]),
                const SizedBox(height: 12),
                Row(children: [
                  Expanded(
                    child: DropdownButtonFormField<int?>(
                      initialValue: _themeId,
                      decoration: const InputDecoration(labelText: 'Motiv (za preporuke)'),
                      items: [const DropdownMenuItem<int?>(value: null, child: Text('Bez motiva')), for (final t in widget.themes) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
                      onChanged: (v) => setState(() => _themeId = v),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: DropdownButtonFormField<GamePhase?>(
                      initialValue: _phase,
                      decoration: const InputDecoration(labelText: 'Faza igre'),
                      items: [const DropdownMenuItem<GamePhase?>(value: null, child: Text('Bez faze')), for (final p in GamePhase.values) DropdownMenuItem<GamePhase?>(value: p, child: Text(p.label))],
                      onChanged: (v) => setState(() => _phase = v),
                    ),
                  ),
                ]),
                CheckboxListTile(contentPadding: EdgeInsets.zero, title: const Text('Premium sadržaj'), value: _premium, onChanged: (v) => setState(() => _premium = v!)),
                SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Aktivan'), value: _active, onChanged: (v) => setState(() => _active = v)),
                Row(children: [
                  AuthImage(fileId: _imageId, width: 128, height: 72),
                  const SizedBox(width: 12),
                  OutlinedButton.icon(onPressed: _upload, icon: const Icon(Icons.upload), label: const Text('Slika kursa')),
                ]),
                if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                const SizedBox(height: 16),
                FilledButton(onPressed: _busy ? null : _save, child: const Text('Sačuvaj')),
              ]),
            ),
          ),
        ),
      );
}

class _LessonsDialog extends StatefulWidget {
  const _LessonsDialog({required this.courseId, required this.title});

  final int courseId;
  final String title;

  @override
  State<_LessonsDialog> createState() => _LessonsDialogState();
}

class _LessonsDialogState extends State<_LessonsDialog> {
  Course? _course;
  CourseLesson? _editing;
  final _form = GlobalKey<FormState>();
  final _order = TextEditingController();
  final _lessonTitle = TextEditingController();
  final _content = TextEditingController();
  final _fen = TextEditingController();
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/courses/${widget.courseId}');
      setState(() {
        _course = Course.fromJson(j as Json);
        _reset();
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  void _reset() {
    _editing = null;
    _order.text = '${(_course?.lessons.length ?? 0) + 1}';
    _lessonTitle.clear();
    _content.clear();
    _fen.clear();
    _error = null;
  }

  void _edit(CourseLesson l) => setState(() {
        _editing = l;
        _order.text = '${l.orderNo}';
        _lessonTitle.text = l.title;
        _content.text = l.content ?? '';
        _fen.text = l.fen ?? '';
      });

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final body = {'orderNo': int.parse(_order.text.trim()), 'title': _lessonTitle.text.trim(), 'content': _content.text.trim(), 'fen': _fen.text.trim().isEmpty ? null : _fen.text.trim()};
    try {
      _editing == null ? await _api.post('/api/courses/${widget.courseId}/lessons', body) : await _api.put('/api/courses/lessons/${_editing!.id}', body);
      if (mounted) showSuccess(context, _editing == null ? 'Lekcija je dodana.' : 'Lekcija je izmijenjena.');
      await _load();
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _delete(CourseLesson l) async {
    if (!await confirmAction(context, title: 'Brisanje lekcije', message: 'Obrisati lekciju "${l.title}"?', confirmLabel: 'Obriši', destructive: true)) return;
    try {
      await _api.delete('/api/courses/lessons/${l.id}');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 900,
          height: 620,
          child: Padding(
            padding: const EdgeInsets.all(20),
            child: Column(children: [
              DialogHeader('Lekcije – ${widget.title}'),
              Expanded(
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Expanded(
                    child: _course == null
                        ? const LoadingView()
                        : _course!.lessons.isEmpty
                            ? const EmptyView(message: 'Kurs još nema lekcija.')
                            : ListView(children: [
                                for (final l in _course!.lessons)
                                  ListTile(
                                    leading: CircleAvatar(child: Text('${l.orderNo}')),
                                    title: Text(l.title),
                                    subtitle: Text(l.content ?? '', maxLines: 2, overflow: TextOverflow.ellipsis),
                                    trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                      IconButton(tooltip: 'Uredi', onPressed: () => _edit(l), icon: const Icon(Icons.edit_outlined)),
                                      IconButton(tooltip: 'Obriši', onPressed: () => _delete(l), icon: const Icon(Icons.delete_outline)),
                                    ]),
                                  ),
                              ]),
                  ),
                  const VerticalDivider(),
                  SizedBox(
                    width: 380,
                    child: Form(
                      key: _form,
                      child: ListView(children: [
                        Text(_editing == null ? 'Nova lekcija' : 'Uređivanje lekcije', style: Theme.of(context).textTheme.titleMedium),
                        const SizedBox(height: 12),
                        TextFormField(controller: _order, decoration: InputDecoration(labelText: 'Redni broj *', errorText: _error?.field('OrderNo')), validator: (v) => Validators.intRange(v, 1, 200, 'Redni broj')),
                        const SizedBox(height: 12),
                        TextFormField(controller: _lessonTitle, decoration: const InputDecoration(labelText: 'Naslov *'), validator: (v) => Validators.length(v, 3, 150, 'Naslov')),
                        const SizedBox(height: 12),
                        TextFormField(controller: _content, maxLines: 6, decoration: const InputDecoration(labelText: 'Sadržaj lekcije *'), validator: (v) => Validators.length(v, 10, 8000, 'Sadržaj')),
                        const SizedBox(height: 12),
                        TextFormField(
                          controller: _fen,
                          decoration: const InputDecoration(labelText: 'FEN pozicija (opciono)'),
                          onChanged: (_) => setState(() {}),
                          validator: (v) => (v?.trim().isEmpty ?? true) || isValidFen(v!.trim()) ? null : 'FEN nije ispravan.',
                        ),
                        if (_fen.text.trim().isNotEmpty && isValidFen(_fen.text.trim())) Padding(padding: const EdgeInsets.only(top: 8), child: Center(child: ChessBoardView(fen: _fen.text.trim(), size: 180))),
                        const SizedBox(height: 12),
                        Row(children: [
                          if (_editing != null) TextButton(onPressed: () => setState(_reset), child: const Text('Odustani')),
                          const Spacer(),
                          FilledButton(onPressed: _save, child: Text(_editing == null ? 'Dodaj lekciju' : 'Sačuvaj')),
                        ]),
                      ]),
                    ),
                  ),
                ]),
              ),
            ]),
          ),
        ),
      );
}
