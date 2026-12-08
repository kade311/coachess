import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class CoachVerificationScreen extends StatefulWidget {
  const CoachVerificationScreen({super.key});

  @override
  State<CoachVerificationScreen> createState() => _CoachVerificationScreenState();
}

class _CoachVerificationScreenState extends State<CoachVerificationScreen> {
  String _search = '';
  VerificationStatus? _status = VerificationStatus.pending;
  int _page = 1;
  PagedResult<CoachVerificationItem>? _result;
  CoachVerificationDetails? _selected;
  bool _loading = false;
  bool _busy = false;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _loadList();
  }

  Future<void> _loadList() async {
    setState(() => _loading = true);
    try {
      final j = await _api.get('/api/coaches/verifications', query: {'search': _search, 'status': _status, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, CoachVerificationItem.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _select(int id) async {
    try {
      final j = await _api.get('/api/coaches/verifications/$id');
      setState(() => _selected = CoachVerificationDetails.fromJson(j as Json));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _approve() async {
    final c = _selected!;
    if (!await confirmAction(context, title: tr('Approve profile'), message: tr('Approve and publish the coach profile of {name}? The profile will become visible to all users.', {'name': c.fullName}), confirmLabel: tr('Approve and publish'))) return;
    await _act(() => _api.post('/api/coaches/verifications/${c.id}/approve'), tr('The coach profile of {name} was approved and published.', {'name': c.fullName}));
  }

  Future<void> _reject() async {
    final c = _selected!;
    final reason = await askReason(context, title: tr('Reject application'), hint: tr('E.g. the FIDE certificate is not readable, please send a new copy.'), confirmLabel: tr('Reject application'));
    if (reason == null) return;
    await _act(() => _api.post('/api/coaches/verifications/${c.id}/reject', {'reason': reason}), tr('The application was rejected and the coach was told the reason.'));
  }

  Future<void> _act(Future<dynamic> Function() call, String success) async {
    setState(() => _busy = true);
    try {
      final j = await call();
      setState(() => _selected = CoachVerificationDetails.fromJson(j as Json));
      if (mounted) showSuccess(context, success);
      await _loadList();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
      SizedBox(
        width: 420,
        child: Card(
          margin: const EdgeInsets.all(16),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(children: [
              SearchField(width: double.infinity, hint: tr('Search by name or FIDE ID'), onChanged: (v) {
                _search = v;
                _page = 1;
                _loadList();
              }),
              const SizedBox(height: 12),
              DropdownFilter<VerificationStatus>(
                label: tr('Application status'),
                width: double.infinity,
                value: _status,
                items: {null: tr('All statuses'), for (final s in VerificationStatus.values) s: s.label},
                onChanged: (v) {
                  _status = v;
                  _page = 1;
                  _loadList();
                },
              ),
              const SizedBox(height: 8),
              Expanded(
                child: _loading && _result == null
                    ? const LoadingView()
                    : (_result?.items.isEmpty ?? true)
                        ? EmptyView(message: tr('No applications match the filters.'))
                        : ListView(children: [
                            for (final c in _result!.items)
                              ListTile(
                                selected: _selected?.id == c.id,
                                leading: AuthImage(fileId: c.profileImageId, circle: true, size: 40, fallbackText: c.fullName),
                                title: Text(c.fullName),
                                subtitle: Text('${c.fideTitleCode ?? tr('no title')} · FIDE ${c.fideRating} · ${Fmt.date(c.submittedAt)}'),
                                trailing: StatusChip(c.status),
                                onTap: () => _select(c.id),
                              ),
                          ]),
              ),
              if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
                _page = p;
                _loadList();
              }),
            ]),
          ),
        ),
      ),
      Expanded(
        child: Card(
          margin: const EdgeInsets.fromLTRB(0, 16, 16, 16),
          child: _selected == null
              ? EmptyView(message: tr('Select an application from the list to see its details.'), icon: Icons.touch_app_outlined)
              : _details(_selected!),
        ),
      ),
    ]);
  }

  Widget _details(CoachVerificationDetails c) {
    final pending = c.status == VerificationStatus.pending;
    return ListView(padding: const EdgeInsets.all(24), children: [
      Row(children: [
        AuthImage(fileId: c.profileImageId, circle: true, size: 72, fallbackText: c.fullName),
        const SizedBox(width: 16),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(c.fullName, style: Theme.of(context).textTheme.headlineSmall),
            Text(c.email),
          ]),
        ),
        StatusChip(c.status),
      ]),
      const Divider(height: 32),
      InfoRow(icon: Icons.workspace_premium_outlined, label: tr('FIDE title'), value: c.fideTitleName ?? tr('No title')),
      InfoRow(icon: Icons.badge_outlined, label: 'FIDE ID', value: c.fideId ?? '—'),
      InfoRow(icon: Icons.trending_up, label: tr('FIDE rating'), value: '${c.fideRating}'),
      InfoRow(icon: Icons.flag_outlined, label: tr('Country'), value: c.countryName ?? '—'),
      InfoRow(icon: Icons.history_edu, label: tr('Experience'), value: tr('{n} years', {'n': c.yearsExperience})),
      InfoRow(icon: Icons.school_outlined, label: tr('Specialization'), value: c.specializationName),
      InfoRow(icon: Icons.event, label: tr('Application sent'), value: Fmt.dateTime(c.submittedAt)),
      if (c.reviewedAt != null) InfoRow(icon: Icons.fact_check_outlined, label: tr('Reviewed by'), value: '${c.reviewedByName ?? '—'}, ${Fmt.dateTime(c.reviewedAt!)}'),
      if (c.rejectionReason != null) InfoRow(icon: Icons.report_outlined, label: tr('Rejection reason'), value: c.rejectionReason!),
      SectionTitle(tr('Biography')),
      Text(c.biography),
      if (c.methodology != null) ...[SectionTitle(tr('Methodology')), Text(c.methodology!)],
      if (c.competitiveExperience != null) ...[SectionTitle(tr('Competitive experience')), Text(c.competitiveExperience!)],
      SectionTitle(tr('Submitted documents')),
      if (c.documents.isEmpty) Text(tr('The applicant has not submitted any documents.')),
      for (final d in c.documents)
        ListTile(
          leading: Icon(d.contentType == 'application/pdf' ? Icons.picture_as_pdf : Icons.image_outlined),
          title: Text(d.documentTypeName),
          subtitle: Text('${d.fileName} · ${(d.sizeBytes / 1024).toStringAsFixed(0)} KB · ${Fmt.date(d.uploadedAt)}'),
          trailing: OutlinedButton.icon(onPressed: () => openDocument(context, _api, d.id, d.fileName), icon: const Icon(Icons.open_in_new), label: Text(tr('Open'))),
        ),
      const SizedBox(height: 24),
      Row(children: [
        FilledButton.icon(
          onPressed: pending && !_busy && c.documents.isNotEmpty ? _approve : null,
          icon: const Icon(Icons.check),
          label: Text(tr('Approve and publish profile')),
        ),
        const SizedBox(width: 12),
        OutlinedButton.icon(
          onPressed: pending && !_busy ? _reject : null,
          icon: const Icon(Icons.close),
          label: Text(tr('Reject application')),
        ),
      ]),
      if (!pending) DisabledReason(reason: tr('This application was already reviewed – an approved or rejected application cannot be changed.')),
      if (pending && c.documents.isEmpty) DisabledReason(reason: tr('It cannot be approved until the applicant submits documents.')),
    ]);
  }
}
