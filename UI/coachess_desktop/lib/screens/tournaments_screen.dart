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
      await Printing.layoutPdf(onLayout: (_) async => bytes, name: 'coachess-tournaments.pdf');
      if (mounted) await saveBytes(context, bytes, 'coachess-tournament-report.pdf', 'pdf', tr('PDF document'));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _changeStatus(Tournament t, TournamentStatus next) async {
    String? reason;
    if (next == TournamentStatus.cancelled) {
      reason = await askReason(context, title: tr('Cancel tournament'), hint: tr('The reason is sent to all registered players; paid entry fees are refunded.'), confirmLabel: tr('Cancel tournament'));
      if (reason == null) return;
    } else if (!mounted || !await confirmAction(context, title: tr('Change status'), message: tr('Change the status of the tournament "{name}" to "{status}"?', {'name': t.name, 'status': next.label}))) {
      return;
    }
    try {
      await _api.post('/api/tournaments/${t.id}/status', {'status': next.name, 'reason': reason});
      if (mounted) showSuccess(context, tr('The tournament status was changed to "{status}".', {'status': next.label}));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _delete(Tournament t) async {
    if (!await confirmAction(context, title: tr('Delete tournament'), message: tr('Permanently delete the tournament "{name}"?', {'name': t.name}), confirmLabel: tr('Delete'), destructive: true)) return;
    try {
      await _api.delete('/api/tournaments/${t.id}');
      if (mounted) showSuccess(context, tr('The tournament was deleted.'));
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
                SearchField(hint: tr('Search tournaments'), onChanged: (v) {
                  _search = v;
                  _page = 1;
                  _load();
                }),
                DropdownFilter<TournamentStatus>(label: tr('Status'), value: _status, items: {null: tr('All'), for (final s in TournamentStatus.values) s: s.label}, onChanged: (v) {
                  _status = v;
                  _page = 1;
                  _load();
                }),
                DateRangeButton(range: _range, onChanged: (r) => setState(() => _range = r)),
                FilledButton.icon(onPressed: _report, icon: const Icon(Icons.picture_as_pdf), label: Text(tr('PDF report'))),
              ]),
              const SizedBox(height: 12),
              Expanded(
                child: _result == null
                    ? const LoadingView()
                    : _result!.items.isEmpty
                        ? EmptyView(message: tr('No tournaments match the filters.'))
                        : SingleChildScrollView(
                            child: DataTable(columnSpacing: 18, columns: [
                              DataColumn(label: Text(tr('Tournament'))),
                              DataColumn(label: Text(tr('Format'))),
                              DataColumn(label: Text(tr('Players'))),
                              DataColumn(label: Text(tr('Entry fee'))),
                              DataColumn(label: Text(tr('Est. revenue'))),
                              DataColumn(label: Text(tr('Start'))),
                              DataColumn(label: Text(tr('Status'))),
                              DataColumn(label: Text(tr('Actions'))),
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
                                  DataCell(Text(t.entryFeeCents == 0 ? tr('Free') : Fmt.money(t.entryFeeCents))),
                                  DataCell(Text(Fmt.money(t.estimatedRevenueCents))),
                                  DataCell(Text(Fmt.dateTime(t.startsAt))),
                                  DataCell(StatusChip(t.status)),
                                  DataCell(Row(children: [
                                    IconButton(tooltip: tr('Registered players'), onPressed: () => _registrations(t), icon: const Icon(Icons.groups_outlined)),
                                    IconButton(
                                      tooltip: t.status == TournamentStatus.completed || t.status == TournamentStatus.cancelled ? tr('A finished or cancelled tournament cannot be edited') : tr('Edit'),
                                      onPressed: t.status == TournamentStatus.completed || t.status == TournamentStatus.cancelled ? null : () => _edit(t),
                                      icon: const Icon(Icons.edit_outlined),
                                    ),
                                    PopupMenuButton<TournamentStatus>(
                                      tooltip: _next[t.status]!.isEmpty ? tr('The status can no longer be changed') : tr('Change status'),
                                      enabled: _next[t.status]!.isNotEmpty,
                                      icon: const Icon(Icons.swap_horiz),
                                      itemBuilder: (_) => [for (final s in _next[t.status]!) PopupMenuItem(value: s, child: Text('→ ${s.label}'))],
                                      onSelected: (s) => _changeStatus(t, s),
                                    ),
                                    IconButton(
                                      tooltip: t.status == TournamentStatus.draft && t.registeredPlayers == 0 ? tr('Delete') : tr('Only draft tournaments without registrations can be deleted – cancel published tournaments instead'),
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
          title: tr('Review before creating'),
          message: tr('{name}\n{format} · {tc} · {rounds} rounds\nMax. players: {max}\nEntry fee: {fee} € · Prize fund: {prize} €\nStart: {start}\nRegistration deadline: {deadline}\n\nThe tournament is created as "Draft"; it is published by changing its status to "Open".', {
            'name': _name.text.trim(), 'format': format, 'tc': tc, 'rounds': _rounds.text, 'max': _maxPlayers.text, 'fee': _fee.text, 'prize': _prize.text,
            'start': Fmt.dateTime(_startsAt), 'deadline': Fmt.dateTime(_deadline),
          }),
          confirmLabel: tr('Create tournament'));
      if (!ok) return;
    }
    setState(() => _busy = true);
    try {
      if (widget.existing == null) {
        await _api.post('/api/tournaments', _request);
        if (mounted) showSuccess(context, tr('The tournament "{name}" was created as "Draft".', {'name': _name.text.trim()}));
        _form.currentState!.reset();
        _name.clear();
        _description.clear();
        setState(() => _imageId = null);
      } else {
        await _api.put('/api/tournaments/${widget.existing!.id}', _request);
        if (mounted) showSuccess(context, tr('The tournament changes were saved.'));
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
          Expanded(child: Text(widget.existing == null ? tr('Quick tournament creation') : tr('Edit tournament'), style: Theme.of(context).textTheme.titleMedium)),
          if (widget.existing != null) IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close), tooltip: tr('Close')),
        ]),
        const SizedBox(height: 12),
        TextFormField(controller: _name, decoration: InputDecoration(labelText: tr('Tournament name *'), errorText: _error?.field('Name')), validator: (v) => Validators.length(v, 3, 150, tr('Name'))),
        const SizedBox(height: 12),
        TextFormField(controller: _description, maxLines: 2, decoration: InputDecoration(labelText: tr('Description')), validator: (v) => Validators.optionalMax(v, 2000, tr('Description'))),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          isExpanded: true,
          initialValue: _formatId,
          decoration: InputDecoration(labelText: tr('Tournament format *'), errorText: _error?.field('TournamentFormatId')),
          items: [for (final f in _formats) DropdownMenuItem(value: f.id, child: Text(f.name))],
          onChanged: (v) => setState(() => _formatId = v),
          validator: (v) => v == null ? tr('Select a tournament format.') : null,
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          isExpanded: true,
          initialValue: _timeControlId,
          decoration: InputDecoration(labelText: tr('Time control *'), errorText: _error?.field('TimeControlId')),
          items: [for (final t in _timeControls) DropdownMenuItem(value: t.id, child: Text(t.name))],
          onChanged: (v) => setState(() => _timeControlId = v),
          validator: (v) => v == null ? tr('Select a time control.') : null,
        ),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: TextFormField(controller: _rounds, decoration: InputDecoration(labelText: tr('Rounds *')), validator: (v) => Validators.intRange(v, 1, 15, tr('Rounds')))),
          const SizedBox(width: 12),
          Expanded(child: TextFormField(controller: _maxPlayers, decoration: InputDecoration(labelText: tr('Max. players *'), errorText: _error?.field('MaxPlayers')), validator: (v) => Validators.intRange(v, 2, 512, tr('Max. players')))),
        ]),
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: TextFormField(controller: _fee, decoration: InputDecoration(labelText: tr('Entry fee (EUR) *'), errorText: _error?.field('EntryFeeCents')), validator: (v) => Validators.money(v, 0, 100000, tr('Entry fee')))),
          const SizedBox(width: 12),
          Expanded(child: TextFormField(controller: _prize, decoration: InputDecoration(labelText: tr('Prize fund (EUR) *')), validator: (v) => Validators.money(v, 0, 10000000, tr('Prize fund')))),
        ]),
        const SizedBox(height: 12),
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.event),
          title: Text(tr('Tournament start')),
          subtitle: Text(Fmt.dateTime(_startsAt)),
          trailing: TextButton(onPressed: () async {
            final v = await pickDateTime(context, _startsAt);
            if (v != null) setState(() => _startsAt = v);
          }, child: Text(tr('Change'))),
        ),
        if (_error?.field('StartsAt') != null) Text(_error!.field('StartsAt')!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.event_busy),
          title: Text(tr('Registration deadline')),
          subtitle: Text(Fmt.dateTime(_deadline)),
          trailing: TextButton(onPressed: () async {
            final v = await pickDateTime(context, _deadline);
            if (v != null) setState(() => _deadline = v);
          }, child: Text(tr('Change'))),
        ),
        if (_error?.field('RegistrationDeadline') != null || _deadline.isAfter(_startsAt))
          Text(_error?.field('RegistrationDeadline') ?? tr('The registration deadline must be before the tournament starts.'), style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
        SwitchListTile(contentPadding: EdgeInsets.zero, title: Text(tr('Free entry for Premium members')), value: _premiumFree, onChanged: (v) => setState(() => _premiumFree = v)),
        Row(children: [
          AuthImage(fileId: _imageId, width: 96, height: 54),
          const SizedBox(width: 12),
          OutlinedButton.icon(onPressed: _uploadImage, icon: const Icon(Icons.upload), label: Text(tr('Tournament image'))),
        ]),
        const SizedBox(height: 16),
        FilledButton(
          onPressed: _busy || _deadline.isAfter(_startsAt) ? null : _save,
          child: Text(widget.existing == null ? tr('Review and create') : tr('Save changes')),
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
    final reason = await askReason(context, title: tr('Cancel registration'), hint: tr('E.g. the player does not meet the tournament requirements.'), confirmLabel: tr('Cancel registration'));
    if (reason == null || !mounted) return;
    try {
      await context.read<ApiClient>().post('/api/tournaments/registrations/${r.id}/cancel', {'reason': reason});
      if (mounted) showSuccess(context, tr('The registration was cancelled, the player was notified and the paid entry fee refunded.'));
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
              DialogHeader(tr('Registered players – {name}', {'name': widget.tournament.name})),
              SearchField(width: double.infinity, hint: tr('Search players'), onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(height: 8),
              Expanded(
                child: _result == null
                    ? const LoadingView()
                    : _result!.items.isEmpty
                        ? EmptyView(message: tr('No registered players.'))
                        : ListView(children: [
                            for (final r in _result!.items)
                              ListTile(
                                leading: AuthImage(fileId: r.player.profileImageId, circle: true, size: 36, fallbackText: r.player.fullName),
                                title: Text('${r.player.fullName} (${r.player.username})'),
                                subtitle: Text(tr('ELO {rating} · registered {date} · {paid}', {'rating': r.player.rating, 'date': Fmt.date(r.createdAt), 'paid': r.isPaid ? tr('Paid') : tr('Not paid')})),
                                trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                  StatusChip(r.status),
                                  IconButton(
                                    tooltip: r.status == BookingStatus.pending || r.status == BookingStatus.confirmed ? tr('Cancel registration') : tr('The registration is not active'),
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
