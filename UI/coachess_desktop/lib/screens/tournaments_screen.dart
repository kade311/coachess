import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:printing/printing.dart';
import 'package:provider/provider.dart';

import '../reports/pdf_reports.dart';
import '../widgets/desktop_widgets.dart';

Future<DateTime?> pickDateTime(BuildContext context, DateTime initial) async {
  final date = await showDatePicker(context: context, initialDate: initial, firstDate: DateTime.now().subtract(const Duration(days: 1)), lastDate: DateTime.now().add(const Duration(days: 730)));
  if (date == null || !context.mounted) return null;
  final time = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(initial));
  if (time == null) return null;
  return DateTime(date.year, date.month, date.day, time.hour, time.minute);
}

class TournamentsScreen extends StatefulWidget {
  const TournamentsScreen({super.key});

  @override
  State<TournamentsScreen> createState() => _TournamentsScreenState();
}

class _TournamentsScreenState extends State<TournamentsScreen> {
  String _search = '';
  TournamentStatus? _status;
  int _page = 1;
  PagedResult<Tournament>? _result;
  DateTimeRange _range = DateTimeRange(start: DateTime.now().subtract(const Duration(days: 180)), end: DateTime.now().add(const Duration(days: 90)));

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/tournaments', query: {'search': _search, 'status': _status, 'page': _page, 'pageSize': 12});
      setState(() => _result = PagedResult.fromJson(j as Json, Tournament.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _report() async {
    try {
      final j = await _api.get('/api/tournaments/report', query: {'from': _range.start, 'to': _range.end});
      final report = TournamentReport.fromJson(j as Json);
      if (!mounted) return;
      final bytes = await PdfReports.tournaments(report, context.read<AuthState>().user!.fullName);
      await Printing.layoutPdf(onLayout: (_) async => bytes, name: 'coachess-turniri.pdf');
      if (mounted) await saveBytes(context, bytes, 'coachess-izvjestaj-turniri.pdf', 'pdf', 'PDF dokument');
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _changeStatus(Tournament t, TournamentStatus next) async {
    String? reason;
    if (next == TournamentStatus.cancelled) {
      reason = await askReason(context, title: 'Otkazivanje turnira', hint: 'Razlog će biti poslan svim prijavljenim igračima; plaćene kotizacije se refundiraju.', confirmLabel: 'Otkaži turnir');
      if (reason == null) return;
    } else if (!mounted || !await confirmAction(context, title: 'Promjena statusa', message: 'Promijeniti status turnira "${t.name}" u "${next.label}"?')) {
      return;
    }
    try {
      await _api.post('/api/tournaments/${t.id}/status', {'status': next.name, 'reason': reason});
      if (mounted) showSuccess(context, 'Status turnira je promijenjen u "${next.label}".');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _delete(Tournament t) async {
    if (!await confirmAction(context, title: 'Brisanje turnira', message: 'Trajno obrisati turnir "${t.name}"?', confirmLabel: 'Obriši', destructive: true)) return;
    try {
      await _api.delete('/api/tournaments/${t.id}');
      if (mounted) showSuccess(context, 'Turnir je obrisan.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit(Tournament t) async {
    final saved = await showDialog<bool>(
      context: context,
      builder: (ctx) => Dialog(
        child: SizedBox(width: 560, child: Padding(padding: const EdgeInsets.all(24), child: TournamentForm(existing: t, onSaved: () => Navigator.pop(ctx, true)))),
      ),
    );
    if (saved == true) await _load();
  }

  Future<void> _registrations(Tournament t) => showDialog(context: context, builder: (_) => _RegistrationsDialog(tournament: t));

  static const _next = {
    TournamentStatus.draft: [TournamentStatus.open, TournamentStatus.cancelled],
    TournamentStatus.open: [TournamentStatus.inProgress, TournamentStatus.cancelled],
    TournamentStatus.inProgress: [TournamentStatus.completed, TournamentStatus.cancelled],
    TournamentStatus.completed: <TournamentStatus>[],
    TournamentStatus.cancelled: <TournamentStatus>[],
  };

  @override
  Widget build(BuildContext context) {
    return Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Expanded(
        child: Card(
          margin: const EdgeInsets.all(16),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Wrap(spacing: 12, runSpacing: 12, crossAxisAlignment: WrapCrossAlignment.center, children: [
                SearchField(hint: 'Pretraga turnira', onChanged: (v) {
                  _search = v;
                  _page = 1;
                  _load();
                }),
                DropdownFilter<TournamentStatus>(label: 'Status', value: _status, items: {null: 'Svi', for (final s in TournamentStatus.values) s: s.label}, onChanged: (v) {
                  _status = v;
                  _page = 1;
                  _load();
                }),
                DateRangeButton(range: _range, onChanged: (r) => setState(() => _range = r)),
                FilledButton.icon(onPressed: _report, icon: const Icon(Icons.picture_as_pdf), label: const Text('PDF izvještaj')),
              ]),
              const SizedBox(height: 12),
              Expanded(
                child: _result == null
                    ? const LoadingView()
                    : _result!.items.isEmpty
                        ? const EmptyView(message: 'Nema turnira za zadane filtere.')
                        : SingleChildScrollView(
                            child: DataTable(columnSpacing: 18, columns: const [
                              DataColumn(label: Text('Turnir')),
                              DataColumn(label: Text('Format')),
                              DataColumn(label: Text('Igrači')),
                              DataColumn(label: Text('Kotizacija')),
                              DataColumn(label: Text('Procj. prihod')),
                              DataColumn(label: Text('Početak')),
                              DataColumn(label: Text('Status')),
                              DataColumn(label: Text('Akcije')),
                            ], rows: [
                              for (final t in _result!.items)
                                DataRow(cells: [
                                  DataCell(Row(children: [
                                    AuthImage(fileId: t.imageFileId, width: 56, height: 32),
                                    const SizedBox(width: 8),
                                    SizedBox(width: 170, child: Text(t.name, overflow: TextOverflow.ellipsis)),
                                  ])),
                                  DataCell(Text('${t.formatName}\n${t.timeControlName}', style: const TextStyle(fontSize: 12))),
                                  DataCell(Text('${t.registeredPlayers}/${t.maxPlayers}')),
                                  DataCell(Text(t.entryFeeCents == 0 ? 'Besplatno' : Fmt.money(t.entryFeeCents))),
                                  DataCell(Text(Fmt.money(t.estimatedRevenueCents))),
                                  DataCell(Text(Fmt.dateTime(t.startsAt))),
                                  DataCell(StatusChip(t.status)),
                                  DataCell(Row(children: [
                                    IconButton(tooltip: 'Prijavljeni igrači', onPressed: () => _registrations(t), icon: const Icon(Icons.groups_outlined)),
                                    IconButton(
                                      tooltip: t.status == TournamentStatus.completed || t.status == TournamentStatus.cancelled ? 'Završeni ili otkazani turnir se ne može uređivati' : 'Uredi',
                                      onPressed: t.status == TournamentStatus.completed || t.status == TournamentStatus.cancelled ? null : () => _edit(t),
                                      icon: const Icon(Icons.edit_outlined),
                                    ),
                                    PopupMenuButton<TournamentStatus>(
                                      tooltip: _next[t.status]!.isEmpty ? 'Status se više ne može mijenjati' : 'Promijeni status',
                                      enabled: _next[t.status]!.isNotEmpty,
                                      icon: const Icon(Icons.swap_horiz),
                                      itemBuilder: (_) => [for (final s in _next[t.status]!) PopupMenuItem(value: s, child: Text('→ ${s.label}'))],
                                      onSelected: (s) => _changeStatus(t, s),
                                    ),
                                    IconButton(
                                      tooltip: t.status == TournamentStatus.draft && t.registeredPlayers == 0 ? 'Obriši' : 'Brisanje je moguće samo za turnire u pripremi bez prijava – objavljene turnire otkažite',
                                      onPressed: t.status == TournamentStatus.draft && t.registeredPlayers == 0 ? () => _delete(t) : null,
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
        width: 400,
        child: Card(
          margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: TournamentForm(onSaved: _load),
          ),
        ),
      ),
    ]);
  }
}

class TournamentForm extends StatefulWidget {
  const TournamentForm({super.key, this.existing, required this.onSaved});

  final Tournament? existing;
  final VoidCallback onSaved;

  @override
  State<TournamentForm> createState() => _TournamentFormState();
}

class _TournamentFormState extends State<TournamentForm> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _description = TextEditingController();
  final _rounds = TextEditingController(text: '7');
  final _maxPlayers = TextEditingController(text: '32');
  final _fee = TextEditingController(text: '0,00');
  final _prize = TextEditingController(text: '0,00');
  List<LookupItem> _formats = [];
  List<TimeControl> _timeControls = [];
  int? _formatId;
  int? _timeControlId;
  DateTime _startsAt = DateTime.now().add(const Duration(days: 14)).copyWith(hour: 18, minute: 0);
  DateTime _deadline = DateTime.now().add(const Duration(days: 13)).copyWith(hour: 18, minute: 0);
  bool _premiumFree = false;
  int? _imageId;
  bool _busy = false;
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    final t = widget.existing;
    if (t != null) {
      _name.text = t.name;
      _description.text = t.description ?? '';
      _rounds.text = '${t.rounds}';
      _maxPlayers.text = '${t.maxPlayers}';
      _fee.text = (t.entryFeeCents / 100).toStringAsFixed(2).replaceAll('.', ',');
      _prize.text = (t.prizeFundCents / 100).toStringAsFixed(2).replaceAll('.', ',');
      _formatId = t.tournamentFormatId;
      _timeControlId = t.timeControlId;
      _startsAt = t.startsAt;
      _deadline = t.registrationDeadline;
      _premiumFree = t.isPremiumFreeEntry;
      _imageId = t.imageFileId;
    }
    _loadLookups();
  }

  Future<void> _loadLookups() async {
    try {
      final results = await Future.wait([_api.get('/api/tournament-formats/lookup'), _api.get('/api/time-controls/lookup')]);
      setState(() {
        _formats = (results[0] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _timeControls = (results[1] as List).map((e) => TimeControl.fromJson(e as Json)).toList();
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _uploadImage() async {
    final picked = await pickImage();
    if (picked == null) return;
    try {
      final j = await _api.upload('/api/files', picked.bytes, picked.name, picked.contentType, {'category': 'TournamentImage'});
      setState(() => _imageId = UploadedFile.fromJson(j as Json).id);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Map<String, dynamic> get _request => {
        'name': _name.text.trim(),
        'description': _description.text.trim().isEmpty ? null : _description.text.trim(),
        'tournamentFormatId': _formatId,
        'timeControlId': _timeControlId,
        'rounds': int.parse(_rounds.text.trim()),
        'maxPlayers': int.parse(_maxPlayers.text.trim()),
        'entryFeeCents': Fmt.parseMoneyToCents(_fee.text),
        'prizeFundCents': Fmt.parseMoneyToCents(_prize.text),
        'startsAt': _startsAt.toUtc().toIso8601String(),
        'registrationDeadline': _deadline.toUtc().toIso8601String(),
        'isPremiumFreeEntry': _premiumFree,
        'imageFileId': _imageId,
      };

  Future<void> _save() async {
    setState(() => _error = null);
    if (!_form.currentState!.validate()) return;
    if (widget.existing == null) {
      final format = _formats.firstWhere((f) => f.id == _formatId).name;
      final tc = _timeControls.firstWhere((t) => t.id == _timeControlId).name;
      final ok = await confirmAction(context,
          title: 'Pregled prije kreiranja',
          message: '${_name.text.trim()}\n$format · $tc · ${_rounds.text} kola\nMaks. igrača: ${_maxPlayers.text}\nKotizacija: ${_fee.text} € · Nagradni fond: ${_prize.text} €\n'
              'Početak: ${Fmt.dateTime(_startsAt)}\nRok za prijave: ${Fmt.dateTime(_deadline)}\n\nTurnir se kreira u statusu "U pripremi"; objavljuje se promjenom statusa u "Otvoren".',
          confirmLabel: 'Kreiraj turnir');
      if (!ok) return;
    }
    setState(() => _busy = true);
    try {
      if (widget.existing == null) {
        await _api.post('/api/tournaments', _request);
        if (mounted) showSuccess(context, 'Turnir "${_name.text.trim()}" je kreiran u statusu "U pripremi".');
        _form.currentState!.reset();
        _name.clear();
        _description.clear();
        setState(() => _imageId = null);
      } else {
        await _api.put('/api/tournaments/${widget.existing!.id}', _request);
        if (mounted) showSuccess(context, 'Izmjene turnira su sačuvane.');
      }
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
    return Form(
      key: _form,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
        Row(children: [
          Expanded(child: Text(widget.existing == null ? 'Brzo kreiranje turnira' : 'Uređivanje turnira', style: Theme.of(context).textTheme.titleMedium)),
          if (widget.existing != null) IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close), tooltip: 'Zatvori'),
        ]),
        const SizedBox(height: 12),
        TextFormField(controller: _name, decoration: InputDecoration(labelText: 'Naziv turnira *', errorText: _error?.field('Name')), validator: (v) => Validators.length(v, 3, 150, 'Naziv')),
        const SizedBox(height: 12),
        TextFormField(controller: _description, maxLines: 2, decoration: const InputDecoration(labelText: 'Opis'), validator: (v) => Validators.optionalMax(v, 2000, 'Opis')),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          initialValue: _formatId,
          decoration: InputDecoration(labelText: 'Format turnira *', errorText: _error?.field('TournamentFormatId')),
          items: [for (final f in _formats) DropdownMenuItem(value: f.id, child: Text(f.name))],
          onChanged: (v) => setState(() => _formatId = v),
          validator: (v) => v == null ? 'Odaberite format turnira.' : null,
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          initialValue: _timeControlId,
          decoration: InputDecoration(labelText: 'Vremenska kontrola *', errorText: _error?.field('TimeControlId')),
          items: [for (final t in _timeControls) DropdownMenuItem(value: t.id, child: Text(t.name))],
          onChanged: (v) => setState(() => _timeControlId = v),
          validator: (v) => v == null ? 'Odaberite vremensku kontrolu.' : null,
        ),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: TextFormField(controller: _rounds, decoration: const InputDecoration(labelText: 'Broj kola *'), validator: (v) => Validators.intRange(v, 1, 15, 'Broj kola'))),
          const SizedBox(width: 12),
          Expanded(child: TextFormField(controller: _maxPlayers, decoration: InputDecoration(labelText: 'Maks. igrača *', errorText: _error?.field('MaxPlayers')), validator: (v) => Validators.intRange(v, 2, 512, 'Maks. igrača'))),
        ]),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: TextFormField(controller: _fee, decoration: InputDecoration(labelText: 'Kotizacija (EUR) *', errorText: _error?.field('EntryFeeCents')), validator: (v) => Validators.money(v, 0, 100000, 'Kotizacija'))),
          const SizedBox(width: 12),
          Expanded(child: TextFormField(controller: _prize, decoration: const InputDecoration(labelText: 'Nagradni fond (EUR) *'), validator: (v) => Validators.money(v, 0, 10000000, 'Nagradni fond'))),
        ]),
        const SizedBox(height: 12),
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.event),
          title: const Text('Početak turnira'),
          subtitle: Text(Fmt.dateTime(_startsAt)),
          trailing: TextButton(onPressed: () async {
            final v = await pickDateTime(context, _startsAt);
            if (v != null) setState(() => _startsAt = v);
          }, child: const Text('Promijeni')),
        ),
        if (_error?.field('StartsAt') != null) Text(_error!.field('StartsAt')!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.event_busy),
          title: const Text('Rok za prijave'),
          subtitle: Text(Fmt.dateTime(_deadline)),
          trailing: TextButton(onPressed: () async {
            final v = await pickDateTime(context, _deadline);
            if (v != null) setState(() => _deadline = v);
          }, child: const Text('Promijeni')),
        ),
        if (_error?.field('RegistrationDeadline') != null || _deadline.isAfter(_startsAt))
          Text(_error?.field('RegistrationDeadline') ?? 'Rok za prijave mora biti prije početka turnira.', style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
        SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Besplatan ulaz za Premium članove'), value: _premiumFree, onChanged: (v) => setState(() => _premiumFree = v)),
        Row(children: [
          AuthImage(fileId: _imageId, width: 96, height: 54),
          const SizedBox(width: 12),
          OutlinedButton.icon(onPressed: _uploadImage, icon: const Icon(Icons.upload), label: const Text('Slika turnira')),
        ]),
        const SizedBox(height: 16),
        FilledButton(
          onPressed: _busy || _deadline.isAfter(_startsAt) ? null : _save,
          child: Text(widget.existing == null ? 'Pregled i kreiranje' : 'Sačuvaj izmjene'),
        ),
      ]),
    );
  }
}

class _RegistrationsDialog extends StatefulWidget {
  const _RegistrationsDialog({required this.tournament});

  final Tournament tournament;

  @override
  State<_RegistrationsDialog> createState() => _RegistrationsDialogState();
}

class _RegistrationsDialogState extends State<_RegistrationsDialog> {
  PagedResult<TournamentRegistration>? _result;
  String _search = '';
  int _page = 1;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await context.read<ApiClient>().get('/api/tournaments/${widget.tournament.id}/registrations', query: {'search': _search, 'page': _page, 'pageSize': 10});
      setState(() => _result = PagedResult.fromJson(j as Json, TournamentRegistration.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _reject(TournamentRegistration r) async {
    final reason = await askReason(context, title: 'Poništavanje registracije', hint: 'Npr. igrač ne ispunjava uslove turnira.', confirmLabel: 'Poništi registraciju');
    if (reason == null || !mounted) return;
    try {
      await context.read<ApiClient>().post('/api/tournaments/registrations/${r.id}/cancel', {'reason': reason});
      if (mounted) showSuccess(context, 'Registracija je poništena, igrač je obaviješten, a plaćena kotizacija refundirana.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 720,
          height: 560,
          child: Padding(
            padding: const EdgeInsets.all(20),
            child: Column(children: [
              DialogHeader('Prijavljeni igrači – ${widget.tournament.name}'),
              SearchField(width: double.infinity, hint: 'Pretraga igrača', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(height: 8),
              Expanded(
                child: _result == null
                    ? const LoadingView()
                    : _result!.items.isEmpty
                        ? const EmptyView(message: 'Nema prijavljenih igrača.')
                        : ListView(children: [
                            for (final r in _result!.items)
                              ListTile(
                                leading: AuthImage(fileId: r.player.profileImageId, circle: true, size: 36, fallbackText: r.player.fullName),
                                title: Text('${r.player.fullName} (${r.player.username})'),
                                subtitle: Text('ELO ${r.player.rating} · prijava ${Fmt.date(r.createdAt)} · ${r.isPaid ? 'Plaćeno' : 'Nije plaćeno'}'),
                                trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                  StatusChip(r.status),
                                  IconButton(
                                    tooltip: r.status == BookingStatus.pending || r.status == BookingStatus.confirmed ? 'Poništi registraciju' : 'Registracija nije aktivna',
                                    onPressed: r.status == BookingStatus.pending || r.status == BookingStatus.confirmed ? () => _reject(r) : null,
                                    icon: const Icon(Icons.person_remove_outlined),
                                  ),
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
        ),
      );
}
