import 'package:coachess_core/coachess_core.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class CoachPanelScreen extends StatefulWidget {
  const CoachPanelScreen({super.key});

  @override
  State<CoachPanelScreen> createState() => _CoachPanelScreenState();
}

class _CoachPanelScreenState extends State<CoachPanelScreen> {
  CoachVerificationDetails? _application;
  bool _loaded = false;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/coaches/application');
      setState(() {
        _application = j == null ? null : CoachVerificationDetails.fromJson(j as Json);
        _loaded = true;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    final app = _application;
    return Scaffold(
      appBar: AppBar(title: Text(user.isCoach ? 'Trenerski panel' : 'Postani trener')),
      body: !_loaded
          ? const LoadingView()
          : app != null && app.status == VerificationStatus.approved
              ? user.isCoach
                  ? _CoachTools(coachProfileId: user.coachProfileId ?? app.id)
                  : const EmptyView(message: 'Vaš profil je odobren! Odjavite se i ponovo prijavite kako biste aktivirali trenerske opcije.', icon: Icons.verified)
              : _ApplicationView(application: app, onChanged: _load),
    );
  }
}

class _ApplicationView extends StatefulWidget {
  const _ApplicationView({required this.application, required this.onChanged});

  final CoachVerificationDetails? application;
  final Future<void> Function() onChanged;

  @override
  State<_ApplicationView> createState() => _ApplicationViewState();
}

class _ApplicationViewState extends State<_ApplicationView> {
  final _form = GlobalKey<FormState>();
  final _fideId = TextEditingController();
  final _rating = TextEditingController(text: '2000');
  final _years = TextEditingController(text: '1');
  final _bio = TextEditingController();
  final _methodology = TextEditingController();
  final _competitive = TextEditingController();
  final _price = TextEditingController(text: '25,00');
  List<LookupItem> _titles = [];
  List<LookupItem> _specs = [];
  List<LookupItem> _docTypes = [];
  int? _titleId;
  int? _specId;
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    final a = widget.application;
    if (a != null) {
      _fideId.text = a.fideId ?? '';
      _rating.text = '${a.fideRating}';
      _years.text = '${a.yearsExperience}';
      _bio.text = a.biography;
      _methodology.text = a.methodology ?? '';
      _competitive.text = a.competitiveExperience ?? '';
    }
    Future.wait([_api.get('/api/fide-titles/lookup'), _api.get('/api/specializations/lookup'), _api.get('/api/document-types/lookup')]).then((r) {
      if (!mounted) return;
      setState(() {
        _titles = (r[0] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _specs = (r[1] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _docTypes = (r[2] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _specId = _specs.where((s) => s.name == a?.specializationName).firstOrNull?.id;
      });
    });
  }

  Future<void> _submit() async {
    setState(() => _error = null);
    if (!_form.currentState!.validate()) return;
    if (!await confirmAction(context, title: 'Slanje prijave', message: 'Poslati prijavu na verifikaciju? Administrator će provjeriti FIDE titulu i dokumente.', confirmLabel: 'Pošalji')) return;
    try {
      await _api.post('/api/coaches/application', {
        'fideTitleId': _titleId,
        'fideId': _fideId.text.trim().isEmpty ? null : _fideId.text.trim(),
        'fideRating': int.parse(_rating.text.trim()),
        'yearsExperience': int.parse(_years.text.trim()),
        'specializationId': _specId,
        'biography': _bio.text.trim(),
        'methodology': _methodology.text.trim().isEmpty ? null : _methodology.text.trim(),
        'competitiveExperience': _competitive.text.trim().isEmpty ? null : _competitive.text.trim(),
        'sessionPriceCents': Fmt.parseMoneyToCents(_price.text),
      });
      if (mounted) showSuccess(context, 'Prijava je poslana. Dodajte dokumente za verifikaciju.');
      await widget.onChanged();
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _uploadDocument() async {
    final typeId = await showDialog<int>(
      context: context,
      builder: (ctx) => SimpleDialog(title: const Text('Tip dokumenta'), children: [for (final t in _docTypes) SimpleDialogOption(onPressed: () => Navigator.pop(ctx, t.id), child: Text(t.name))]),
    );
    if (typeId == null) return;
    final file = await openFile(acceptedTypeGroups: const [XTypeGroup(label: 'Dokumenti', extensions: ['pdf', 'png', 'jpg', 'jpeg'])]);
    if (file == null || !mounted) return;
    final name = file.name.toLowerCase();
    final type = name.endsWith('.pdf') ? 'application/pdf' : name.endsWith('.png') ? 'image/png' : 'image/jpeg';
    try {
      final uploaded = UploadedFile.fromJson(await _api.upload('/api/files', await file.readAsBytes(), file.name, type, {'category': 'CoachDocument'}) as Json);
      await _api.post('/api/coaches/application/documents?fileId=${uploaded.id}&documentTypeId=$typeId');
      if (mounted) showSuccess(context, 'Dokument "${file.name}" je dodan prijavi.');
      await widget.onChanged();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final a = widget.application;
    final editable = a == null || a.status == VerificationStatus.rejected;
    return ListView(padding: const EdgeInsets.all(16), children: [
      if (a != null)
        Card(
          color: a.status == VerificationStatus.rejected ? Colors.red.shade50 : Colors.orange.shade50,
          child: ListTile(
            leading: Icon(a.status == VerificationStatus.rejected ? Icons.cancel : Icons.hourglass_top),
            title: Text('Status prijave: ${a.status.label}'),
            subtitle: Text(a.status == VerificationStatus.rejected ? 'Razlog: ${a.rejectionReason ?? '-'}\nIspravite podatke i pošaljite ponovo.' : 'Prijava je poslana ${Fmt.dateTime(a.submittedAt)} i čeka verifikaciju.'),
          ),
        ),
      if (a != null) ...[
        SectionTitle('Dokumenti (${a.documents.length})', trailing: TextButton.icon(onPressed: _uploadDocument, icon: const Icon(Icons.upload_file), label: const Text('Dodaj'))),
        for (final d in a.documents) ListTile(leading: const Icon(Icons.description), title: Text(d.documentTypeName), subtitle: Text(d.fileName)),
        if (a.documents.isEmpty) const DisabledReason(reason: 'Prijava ne može biti odobrena bez FIDE certifikata i ličnog dokumenta.'),
      ],
      if (editable)
        Form(
          key: _form,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            const SectionTitle('Podaci za verifikaciju'),
            DropdownButtonFormField<int?>(
              initialValue: _titleId,
              decoration: const InputDecoration(labelText: 'FIDE titula'),
              items: [const DropdownMenuItem<int?>(value: null, child: Text('Bez titule')), for (final t in _titles) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
              onChanged: (v) => setState(() => _titleId = v),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _fideId,
              keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: 'FIDE ID', helperText: '4-10 cifara', errorText: _error?.field('FideId')),
              validator: (v) => (v?.trim().isEmpty ?? true) || RegExp(r'^\d{4,10}$').hasMatch(v!.trim()) ? null : 'FIDE ID mora sadržavati 4-10 cifara.',
            ),
            const SizedBox(height: 12),
            Row(children: [
              Expanded(child: TextFormField(controller: _rating, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'FIDE rejting *'), validator: (v) => Validators.intRange(v, 1000, 3000, 'FIDE rejting'))),
              const SizedBox(width: 12),
              Expanded(child: TextFormField(controller: _years, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Godine iskustva *'), validator: (v) => Validators.intRange(v, 0, 60, 'Godine iskustva'))),
            ]),
            const SizedBox(height: 12),
            DropdownButtonFormField<int>(
              initialValue: _specId,
              decoration: const InputDecoration(labelText: 'Specijalizacija *'),
              items: [for (final s in _specs) DropdownMenuItem(value: s.id, child: Text(s.name))],
              onChanged: (v) => setState(() => _specId = v),
              validator: (v) => v == null ? 'Odaberite specijalizaciju.' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(controller: _price, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Cijena po sesiji od 60 min (EUR) *'), validator: (v) => Validators.money(v, 500, 50000, 'Cijena')),
            const SizedBox(height: 12),
            TextFormField(controller: _bio, maxLines: 4, decoration: InputDecoration(labelText: 'Biografija *', errorText: _error?.field('Biography')), validator: (v) => Validators.length(v, 30, 2000, 'Biografija')),
            const SizedBox(height: 12),
            TextFormField(controller: _methodology, maxLines: 3, decoration: const InputDecoration(labelText: 'Metodologija rada'), validator: (v) => Validators.optionalMax(v, 1000, 'Metodologija')),
            const SizedBox(height: 12),
            TextFormField(controller: _competitive, maxLines: 3, decoration: const InputDecoration(labelText: 'Takmičarsko iskustvo'), validator: (v) => Validators.optionalMax(v, 1000, 'Takmičarsko iskustvo')),
            if (_error != null && _error!.fieldErrors.isEmpty) Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
            const SizedBox(height: 16),
            FilledButton(onPressed: _submit, child: Text(a == null ? 'Pošalji prijavu' : 'Pošalji ponovo')),
          ]),
        ),
    ]);
  }
}

class _CoachTools extends StatefulWidget {
  const _CoachTools({required this.coachProfileId});

  final int coachProfileId;

  @override
  State<_CoachTools> createState() => _CoachToolsState();
}

class _CoachToolsState extends State<_CoachTools> {
  List<CoachAvailability> _availability = [];
  List<Booking> _bookings = [];
  List<GroupSession> _sessions = [];

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([
        _api.get('/api/coaches/${widget.coachProfileId}/availability'),
        _api.get('/api/bookings/mine', query: {'asCoach': true, 'pageSize': 50}),
        _api.get('/api/group-sessions', query: {'coachProfileId': widget.coachProfileId, 'upcomingOnly': false, 'pageSize': 50}),
      ]);
      setState(() {
        _availability = (r[0] as List).map((e) => CoachAvailability.fromJson(e as Json)).toList();
        _bookings = PagedResult.fromJson(r[1] as Json, Booking.fromJson).items;
        _sessions = PagedResult.fromJson(r[2] as Json, GroupSession.fromJson).items;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _act(Future<dynamic> Function() call, String message) async {
    try {
      await call();
      if (mounted) showSuccess(context, message);
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _addAvailability() async {
    var day = DayOfWeekName.monday;
    var start = const TimeOfDay(hour: 9, minute: 0);
    var end = const TimeOfDay(hour: 12, minute: 0);
    String fmt(TimeOfDay t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => AlertDialog(
          title: const Text('Novi interval dostupnosti (UTC)'),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            DropdownButtonFormField<DayOfWeekName>(
              initialValue: day,
              decoration: const InputDecoration(labelText: 'Dan'),
              items: [for (final d in DayOfWeekName.values) DropdownMenuItem(value: d, child: Text(const ['Nedjelja', 'Ponedjeljak', 'Utorak', 'Srijeda', 'Četvrtak', 'Petak', 'Subota'][d.index]))],
              onChanged: (v) => setLocal(() => day = v!),
            ),
            ListTile(title: const Text('Od'), trailing: Text(fmt(start)), onTap: () async {
              final t = await showTimePicker(context: ctx, initialTime: start);
              if (t != null) setLocal(() => start = t);
            }),
            ListTile(title: const Text('Do'), trailing: Text(fmt(end)), onTap: () async {
              final t = await showTimePicker(context: ctx, initialTime: end);
              if (t != null) setLocal(() => end = t);
            }),
            if (end.hour * 60 + end.minute - start.hour * 60 - start.minute < 60) const DisabledReason(reason: 'Kraj mora biti najmanje 60 minuta nakon početka.'),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Odustani')),
            FilledButton(onPressed: end.hour * 60 + end.minute - start.hour * 60 - start.minute < 60 ? null : () => Navigator.pop(ctx, true), child: const Text('Dodaj')),
          ],
        ),
      ),
    );
    if (ok != true) return;
    final dayName = day.name[0].toUpperCase() + day.name.substring(1);
    await _act(() => _api.post('/api/coaches/availability', {'dayOfWeek': dayName, 'startTime': '${fmt(start)}:00', 'endTime': '${fmt(end)}:00'}), 'Interval dostupnosti je dodan.');
  }

  Future<void> _complete(Booking b) async {
    final controller = TextEditingController();
    final form = GlobalKey<FormState>();
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Završetak treninga'),
        content: Form(
          key: form,
          child: TextFormField(
            controller: controller,
            maxLines: 5,
            decoration: InputDecoration(labelText: b.format == SessionFormat.pgnAnalysis ? 'Komentarisana analiza *' : 'Povratna informacija (opciono)'),
            validator: (v) => b.format == SessionFormat.pgnAnalysis ? Validators.length(v, 10, 4000, 'Analiza') : Validators.optionalMax(v, 4000, 'Povratna informacija'),
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Odustani')),
          FilledButton(onPressed: () => form.currentState!.validate() ? Navigator.pop(ctx, true) : null, child: const Text('Označi završenim')),
        ],
      ),
    );
    if (ok == true) await _act(() => _api.post('/api/bookings/${b.id}/complete', {'coachFeedback': controller.text.trim()}), 'Trening je označen kao završen.');
  }

  Future<void> _cancel(Booking b) async {
    final reason = await askReason(context, title: 'Otkazivanje / odbijanje treninga', hint: 'Razlog se šalje polazniku, a plaćeni iznos se refundira.', confirmLabel: 'Otkaži');
    if (reason != null) await _act(() => _api.post('/api/bookings/${b.id}/cancel', {'reason': reason}), 'Trening je otkazan i polaznik je obaviješten.');
  }

  Future<void> _newSession() async {
    final saved = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => const _GroupSessionForm()));
    if (saved == true) await _load();
  }

  @override
  Widget build(BuildContext context) => RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          SectionTitle('Dostupnost (UTC)', trailing: TextButton.icon(onPressed: _addAvailability, icon: const Icon(Icons.add), label: const Text('Dodaj'))),
          if (_availability.isEmpty) const Text('Niste definisali dostupnost – polaznici ne mogu rezervisati termine.'),
          for (final a in _availability)
            ListTile(
              dense: true,
              leading: const Icon(Icons.schedule),
              title: Text('${const ['Nedjelja', 'Ponedjeljak', 'Utorak', 'Srijeda', 'Četvrtak', 'Petak', 'Subota'][a.dayOfWeek.index]}: ${a.startTime.substring(0, 5)} – ${a.endTime.substring(0, 5)}'),
              trailing: IconButton(
                tooltip: 'Ukloni',
                icon: const Icon(Icons.delete_outline),
                onPressed: () async {
                  if (await confirmAction(context, title: 'Uklanjanje intervala', message: 'Ukloniti ovaj interval dostupnosti?', confirmLabel: 'Ukloni', destructive: true)) {
                    await _act(() => _api.delete('/api/coaches/availability/${a.id}'), 'Interval je uklonjen.');
                  }
                },
              ),
            ),
          const SectionTitle('Moji treninzi kao trener'),
          if (_bookings.isEmpty) const Text('Nemate rezervacija.'),
          for (final b in _bookings)
            Card(
              child: ListTile(
                title: Text('${b.studentName} · ${b.format.label}'),
                subtitle: Text('${Fmt.dateTime(b.startsAt)} · ${b.focus ?? ''}${b.isPaid ? ' · Plaćeno' : ''}'),
                trailing: PopupMenuButton<String>(
                  enabled: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed,
                  tooltip: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed ? 'Akcije' : 'Rezervacija je ${b.status.label.toLowerCase()}',
                  icon: StatusChip(b.status),
                  onSelected: (v) => v == 'complete' ? _complete(b) : _cancel(b),
                  itemBuilder: (_) => [
                    if (b.status == BookingStatus.confirmed) const PopupMenuItem(value: 'complete', child: Text('Označi završenim')),
                    const PopupMenuItem(value: 'cancel', child: Text('Otkaži / odbij uz razlog')),
                  ],
                ),
              ),
            ),
          SectionTitle('Moje grupne sesije', trailing: TextButton.icon(onPressed: _newSession, icon: const Icon(Icons.add), label: const Text('Nova'))),
          for (final s in _sessions)
            Card(
              child: ListTile(
                title: Text(s.title),
                subtitle: Text('${Fmt.dateTime(s.startsAt)} · ${s.takenSeats}/${s.capacity} mjesta'),
                trailing: PopupMenuButton<String>(
                  enabled: s.status == GroupSessionStatus.scheduled,
                  icon: StatusChip(s.status),
                  onSelected: (v) async {
                    if (v == 'complete') {
                      await _act(() => _api.post('/api/group-sessions/${s.id}/complete'), 'Sesija je označena kao održana.');
                    } else {
                      final reason = await askReason(context, title: 'Otkazivanje sesije', hint: 'Razlog se šalje svim učesnicima.', confirmLabel: 'Otkaži sesiju');
                      if (reason != null) await _act(() => _api.post('/api/group-sessions/${s.id}/cancel', {'reason': reason}), 'Sesija je otkazana.');
                    }
                  },
                  itemBuilder: (_) => [
                    if (s.startsAt.isBefore(DateTime.now())) const PopupMenuItem(value: 'complete', child: Text('Označi održanom')),
                    const PopupMenuItem(value: 'cancel', child: Text('Otkaži uz razlog')),
                  ],
                ),
              ),
            ),
        ]),
      );
}

class _GroupSessionForm extends StatefulWidget {
  const _GroupSessionForm();

  @override
  State<_GroupSessionForm> createState() => _GroupSessionFormState();
}

class _GroupSessionFormState extends State<_GroupSessionForm> {
  final _form = GlobalKey<FormState>();
  final _title = TextEditingController();
  final _description = TextEditingController();
  final _duration = TextEditingController(text: '90');
  final _capacity = TextEditingController(text: '10');
  final _price = TextEditingController(text: '10,00');
  DifficultyLevel _level = DifficultyLevel.intermediate;
  DateTime _startsAt = DateTime.now().add(const Duration(days: 3)).copyWith(hour: 18, minute: 0);
  ApiException? _error;

  Future<void> _pick() async {
    final date = await showDatePicker(context: context, initialDate: _startsAt, firstDate: DateTime.now(), lastDate: DateTime.now().add(const Duration(days: 365)));
    if (date == null || !mounted) return;
    final time = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(_startsAt));
    if (time != null) setState(() => _startsAt = DateTime(date.year, date.month, date.day, time.hour, time.minute));
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/group-sessions', {
        'title': _title.text.trim(),
        'description': _description.text.trim(),
        'level': _level.name,
        'startsAt': _startsAt.toUtc().toIso8601String(),
        'durationMinutes': int.parse(_duration.text.trim()),
        'capacity': int.parse(_capacity.text.trim()),
        'pricePerSeatCents': Fmt.parseMoneyToCents(_price.text),
      });
      if (!mounted) return;
      showSuccess(context, 'Grupna sesija "${_title.text.trim()}" je objavljena.');
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Nova grupna sesija')),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            TextFormField(controller: _title, decoration: InputDecoration(labelText: 'Naziv *', errorText: _error?.field('Title')), validator: (v) => Validators.length(v, 3, 120, 'Naziv')),
            const SizedBox(height: 12),
            TextFormField(controller: _description, maxLines: 3, decoration: const InputDecoration(labelText: 'Opis'), validator: (v) => Validators.optionalMax(v, 2000, 'Opis')),
            const SizedBox(height: 12),
            DropdownButtonFormField<DifficultyLevel>(
              initialValue: _level,
              decoration: const InputDecoration(labelText: 'Nivo *'),
              items: [for (final l in DifficultyLevel.values) DropdownMenuItem(value: l, child: Text(l.label))],
              onChanged: (v) => setState(() => _level = v!),
            ),
            ListTile(contentPadding: EdgeInsets.zero, leading: const Icon(Icons.event), title: Text(Fmt.dateTime(_startsAt)), trailing: TextButton(onPressed: _pick, child: const Text('Promijeni'))),
            if (_error?.field('StartsAt') != null) Text(_error!.field('StartsAt')!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
            Row(children: [
              Expanded(child: TextFormField(controller: _duration, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Trajanje (min) *'), validator: (v) => Validators.intRange(v, 30, 240, 'Trajanje'))),
              const SizedBox(width: 12),
              Expanded(child: TextFormField(controller: _capacity, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Kapacitet *'), validator: (v) => Validators.intRange(v, 2, 100, 'Kapacitet'))),
            ]),
            const SizedBox(height: 12),
            TextFormField(controller: _price, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Cijena po mjestu (EUR) *'), validator: (v) => Validators.money(v, 0, 50000, 'Cijena')),
            if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
            const SizedBox(height: 16),
            FilledButton(onPressed: _save, child: const Text('Objavi sesiju')),
          ]),
        ),
      );
}
