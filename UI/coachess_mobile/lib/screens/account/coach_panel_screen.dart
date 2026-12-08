import 'package:coachess_core/coachess_core.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';


List<String> get _dayNames => [tr('Sunday'), tr('Monday'), tr('Tuesday'), tr('Wednesday'), tr('Thursday'), tr('Friday'), tr('Saturday')];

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
      appBar: AppBar(title: Text(user.isCoach ? tr('Coach panel') : tr('Become a coach'))),
      body: !_loaded
          ? const LoadingView()
          : app != null && app.status == VerificationStatus.approved
              ? user.isCoach
                  ? _CoachTools(coachProfileId: user.coachProfileId ?? app.id)
                  : EmptyView(message: tr('Your profile was approved! Sign out and sign in again to unlock the coach options.'), icon: Icons.verified)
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
    if (!await confirmAction(context, title: tr('Submit application'), message: tr('Submit the application for verification? An administrator will check your FIDE title and documents.'), confirmLabel: tr('Send'))) return;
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
      if (mounted) showSuccess(context, tr('The application was sent. Add the documents for verification.'));
      await widget.onChanged();
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _uploadDocument() async {
    final typeId = await showDialog<int>(
      context: context,
      builder: (ctx) => SimpleDialog(title: Text(tr('Document type')), children: [for (final t in _docTypes) SimpleDialogOption(onPressed: () => Navigator.pop(ctx, t.id), child: Text(t.name))]),
    );
    if (typeId == null) return;
    final file = await openFile(acceptedTypeGroups: [XTypeGroup(label: tr('Documents'), extensions: const ['pdf', 'png', 'jpg', 'jpeg'])]);
    if (file == null || !mounted) return;
    final name = file.name.toLowerCase();
    final type = name.endsWith('.pdf') ? 'application/pdf' : name.endsWith('.png') ? 'image/png' : 'image/jpeg';
    try {
      final uploaded = UploadedFile.fromJson(await _api.upload('/api/files', await file.readAsBytes(), file.name, type, {'category': 'CoachDocument'}) as Json);
      await _api.post('/api/coaches/application/documents?fileId=${uploaded.id}&documentTypeId=$typeId');
      if (mounted) showSuccess(context, tr('The document "{name}" was added to the application.', {'name': file.name}));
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
            title: Text(tr('Application status: {status}', {'status': a.status.label})),
            subtitle: Text(a.status == VerificationStatus.rejected ? tr('Reason: {reason}\nCorrect the details and send it again.', {'reason': a.rejectionReason ?? '-'}) : tr('The application was sent on {date} and is awaiting verification.', {'date': Fmt.dateTime(a.submittedAt)})),
          ),
        ),
      if (a != null) ...[
        SectionTitle(tr('Documents ({n})', {'n': a.documents.length}), trailing: TextButton.icon(onPressed: _uploadDocument, icon: const Icon(Icons.upload_file), label: Text(tr('Add')))),
        for (final d in a.documents) ListTile(leading: const Icon(Icons.description), title: Text(d.documentTypeName), subtitle: Text(d.fileName)),
        if (a.documents.isEmpty) DisabledReason(reason: tr('The application cannot be approved without a FIDE certificate and an ID document.')),
      ],
      if (editable)
        Form(
          key: _form,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            SectionTitle(tr('Verification details')),
            DropdownButtonFormField<int?>(
              isExpanded: true,
              initialValue: _titleId,
              decoration: InputDecoration(labelText: tr('FIDE title')),
              items: [DropdownMenuItem<int?>(value: null, child: Text(tr('No title'))), for (final t in _titles) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
              onChanged: (v) => setState(() => _titleId = v),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _fideId,
              keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: 'FIDE ID', helperText: tr('4-10 digits'), errorText: _error?.field('FideId')),
              validator: (v) => (v?.trim().isEmpty ?? true) || RegExp(r'^\d{4,10}$').hasMatch(v!.trim()) ? null : tr('The FIDE ID must have 4-10 digits.'),
            ),
            const SizedBox(height: 12),
            Row(children: [
              Expanded(child: TextFormField(controller: _rating, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('FIDE rating *')), validator: (v) => Validators.intRange(v, 1000, 3000, tr('FIDE rating')))),
              const SizedBox(width: 12),
              Expanded(child: TextFormField(controller: _years, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Years of experience *')), validator: (v) => Validators.intRange(v, 0, 60, tr('Years of experience')))),
            ]),
            const SizedBox(height: 12),
            DropdownButtonFormField<int>(
              isExpanded: true,
              initialValue: _specId,
              decoration: InputDecoration(labelText: tr('Specialization *')),
              items: [for (final s in _specs) DropdownMenuItem(value: s.id, child: Text(s.name))],
              onChanged: (v) => setState(() => _specId = v),
              validator: (v) => v == null ? tr('Select a specialization.') : null,
            ),
            const SizedBox(height: 12),
            TextFormField(controller: _price, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Price per 60-min session (EUR) *')), validator: (v) => Validators.money(v, 500, 50000, tr('Price'))),
            const SizedBox(height: 12),
            TextFormField(controller: _bio, maxLines: 4, decoration: InputDecoration(labelText: tr('Biography *'), errorText: _error?.field('Biography')), validator: (v) => Validators.length(v, 30, 2000, tr('Biography'))),
            const SizedBox(height: 12),
            TextFormField(controller: _methodology, maxLines: 3, decoration: InputDecoration(labelText: tr('Teaching methodology')), validator: (v) => Validators.optionalMax(v, 1000, tr('Methodology'))),
            const SizedBox(height: 12),
            TextFormField(controller: _competitive, maxLines: 3, decoration: InputDecoration(labelText: tr('Competitive experience')), validator: (v) => Validators.optionalMax(v, 1000, tr('Competitive experience'))),
            if (_error != null && _error!.fieldErrors.isEmpty) Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
            const SizedBox(height: 16),
            FilledButton(onPressed: _submit, child: Text(a == null ? tr('Send application') : tr('Send again'))),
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
          title: Text(tr('New availability window (UTC)')),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            DropdownButtonFormField<DayOfWeekName>(
              isExpanded: true,
              initialValue: day,
              decoration: InputDecoration(labelText: tr('Day')),
              items: [for (final d in DayOfWeekName.values) DropdownMenuItem(value: d, child: Text(_dayNames[d.index]))],
              onChanged: (v) => setLocal(() => day = v!),
            ),
            ListTile(title: Text(tr('From')), trailing: Text(fmt(start)), onTap: () async {
              final t = await showTimePicker(context: ctx, initialTime: start);
              if (t != null) setLocal(() => start = t);
            }),
            ListTile(title: Text(tr('To')), trailing: Text(fmt(end)), onTap: () async {
              final t = await showTimePicker(context: ctx, initialTime: end);
              if (t != null) setLocal(() => end = t);
            }),
            if (end.hour * 60 + end.minute - start.hour * 60 - start.minute < 60) DisabledReason(reason: tr('The end must be at least 60 minutes after the start.')),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: Text(tr('Cancel'))),
            FilledButton(onPressed: end.hour * 60 + end.minute - start.hour * 60 - start.minute < 60 ? null : () => Navigator.pop(ctx, true), child: Text(tr('Add'))),
          ],
        ),
      ),
    );
    if (ok != true) return;
    final dayName = day.name[0].toUpperCase() + day.name.substring(1);
    await _act(() => _api.post('/api/coaches/availability', {'dayOfWeek': dayName, 'startTime': '${fmt(start)}:00', 'endTime': '${fmt(end)}:00'}), tr('The availability window was added.'));
  }

  Future<void> _complete(Booking b) async {
    final controller = TextEditingController();
    final form = GlobalKey<FormState>();
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(tr('Complete lesson')),
        content: Form(
          key: form,
          child: TextFormField(
            controller: controller,
            maxLines: 5,
            decoration: InputDecoration(labelText: b.format == SessionFormat.pgnAnalysis ? tr('Annotated analysis *') : tr('Feedback (optional)')),
            validator: (v) => b.format == SessionFormat.pgnAnalysis ? Validators.length(v, 10, 4000, tr('Analysis')) : Validators.optionalMax(v, 4000, tr('Feedback')),
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: Text(tr('Cancel'))),
          FilledButton(onPressed: () => form.currentState!.validate() ? Navigator.pop(ctx, true) : null, child: Text(tr('Mark as completed'))),
        ],
      ),
    );
    if (ok == true) await _act(() => _api.post('/api/bookings/${b.id}/complete', {'coachFeedback': controller.text.trim()}), tr('The lesson was marked as completed.|training'));
  }

  Future<void> _cancel(Booking b) async {
    final reason = await askReason(context, title: tr('Cancel / decline lesson'), hint: tr('The reason is sent to the student and the paid amount is refunded.'), confirmLabel: tr('Cancel|action'));
    if (reason != null) await _act(() => _api.post('/api/bookings/${b.id}/cancel', {'reason': reason}), tr('The lesson was cancelled and the student notified.'));
  }

  Future<void> _newSession() async {
    final saved = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => const _GroupSessionForm()));
    if (saved == true) await _load();
  }

  @override
  Widget build(BuildContext context) => RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          SectionTitle(tr('Availability (UTC)'), trailing: TextButton.icon(onPressed: _addAvailability, icon: const Icon(Icons.add), label: Text(tr('Add')))),
          if (_availability.isEmpty) Text(tr('You have not set your availability – students cannot book lessons.')),
          for (final a in _availability)
            ListTile(
              dense: true,
              leading: const Icon(Icons.schedule),
              title: Text('${_dayNames[a.dayOfWeek.index]}: ${a.startTime.substring(0, 5)} – ${a.endTime.substring(0, 5)}'),
              trailing: IconButton(
                tooltip: tr('Remove'),
                icon: const Icon(Icons.delete_outline),
                onPressed: () async {
                  if (await confirmAction(context, title: tr('Remove window'), message: tr('Remove this availability window?'), confirmLabel: tr('Remove'), destructive: true)) {
                    await _act(() => _api.delete('/api/coaches/availability/${a.id}'), tr('The window was removed.'));
                  }
                },
              ),
            ),
          SectionTitle(tr('My lessons as a coach')),
          if (_bookings.isEmpty) Text(tr('You have no bookings.')),
          for (final b in _bookings)
            Card(
              child: ListTile(
                title: Text('${b.studentName} · ${b.format.label}'),
                subtitle: Text('${Fmt.dateTime(b.startsAt)} · ${b.focus ?? ''}${b.isPaid ? ' · ${tr('Paid')}' : ''}'),
                trailing: PopupMenuButton<String>(
                  enabled: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed,
                  tooltip: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed ? tr('Actions') : tr('The booking is {status}', {'status': b.status.label.toLowerCase()}),
                  icon: StatusChip(b.status),
                  onSelected: (v) => v == 'complete' ? _complete(b) : _cancel(b),
                  itemBuilder: (_) => [
                    if (b.status == BookingStatus.confirmed) PopupMenuItem(value: 'complete', child: Text(tr('Mark as completed'))),
                    PopupMenuItem(value: 'cancel', child: Text(tr('Cancel / decline with a reason'))),
                  ],
                ),
              ),
            ),
          SectionTitle(tr('My group sessions'), trailing: TextButton.icon(onPressed: _newSession, icon: const Icon(Icons.add), label: Text(tr('New')))),
          for (final s in _sessions)
            Card(
              child: ListTile(
                title: Text(s.title),
                subtitle: Text('${Fmt.dateTime(s.startsAt)} · ${tr('{taken}/{capacity} seats', {'taken': s.takenSeats, 'capacity': s.capacity})}'),
                trailing: PopupMenuButton<String>(
                  enabled: s.status == GroupSessionStatus.scheduled,
                  icon: StatusChip(s.status),
                  onSelected: (v) async {
                    if (v == 'complete') {
                      await _act(() => _api.post('/api/group-sessions/${s.id}/complete'), tr('The session was marked as held.'));
                    } else {
                      final reason = await askReason(context, title: tr('Cancel session'), hint: tr('The reason is sent to all participants.'), confirmLabel: tr('Cancel session'));
                      if (reason != null) await _act(() => _api.post('/api/group-sessions/${s.id}/cancel', {'reason': reason}), tr('The session was cancelled.'));
                    }
                  },
                  itemBuilder: (_) => [
                    if (s.startsAt.isBefore(DateTime.now())) PopupMenuItem(value: 'complete', child: Text(tr('Mark as held'))),
                    PopupMenuItem(value: 'cancel', child: Text(tr('Cancel with a reason'))),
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
      showSuccess(context, tr('The group session "{title}" was published.', {'title': _title.text.trim()}));
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('New group session'))),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            TextFormField(controller: _title, decoration: InputDecoration(labelText: tr('Title *'), errorText: _error?.field('Title')), validator: (v) => Validators.length(v, 3, 120, tr('Title'))),
            const SizedBox(height: 12),
            TextFormField(controller: _description, maxLines: 3, decoration: InputDecoration(labelText: tr('Description')), validator: (v) => Validators.optionalMax(v, 2000, tr('Description'))),
            const SizedBox(height: 12),
            DropdownButtonFormField<DifficultyLevel>(
              isExpanded: true,
              initialValue: _level,
              decoration: InputDecoration(labelText: tr('Level *')),
              items: [for (final l in DifficultyLevel.values) DropdownMenuItem(value: l, child: Text(l.label))],
              onChanged: (v) => setState(() => _level = v!),
            ),
            ListTile(contentPadding: EdgeInsets.zero, leading: const Icon(Icons.event), title: Text(Fmt.dateTime(_startsAt)), trailing: TextButton(onPressed: _pick, child: Text(tr('Change')))),
            if (_error?.field('StartsAt') != null) Text(_error!.field('StartsAt')!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 12)),
            Row(children: [
              Expanded(child: TextFormField(controller: _duration, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Duration (min) *')), validator: (v) => Validators.intRange(v, 30, 240, tr('Duration')))),
              const SizedBox(width: 12),
              Expanded(child: TextFormField(controller: _capacity, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Capacity *')), validator: (v) => Validators.intRange(v, 2, 100, tr('Capacity')))),
            ]),
            const SizedBox(height: 12),
            TextFormField(controller: _price, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Price per seat (EUR) *')), validator: (v) => Validators.money(v, 0, 50000, tr('Price'))),
            if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
            const SizedBox(height: 16),
            FilledButton(onPressed: _save, child: Text(tr('Publish session'))),
          ]),
        ),
      );
}
