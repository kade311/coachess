import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:printing/printing.dart';
import 'package:provider/provider.dart';

import '../reports/pdf_reports.dart';
import '../widgets/desktop_widgets.dart';

class TransactionsScreen extends StatefulWidget {
  const TransactionsScreen({super.key});

  @override
  State<TransactionsScreen> createState() => _TransactionsScreenState();
}

class _TransactionsScreenState extends State<TransactionsScreen> {
  String _search = '';
  PaymentPurpose? _purpose;
  PaymentStatus? _status;
  DateTimeRange _range = DateTimeRange(start: DateTime.now().subtract(const Duration(days: 90)), end: DateTime.now());
  int _page = 1;
  PagedResult<Payment>? _result;
  FinanceSummary? _summary;
  Timer? _timer;

  ApiClient get _api => context.read<ApiClient>();

  Map<String, dynamic> get _query => {'search': _search, 'purpose': _purpose, 'status': _status, 'from': _range.start, 'to': _range.end, 'page': _page, 'pageSize': 15};

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(seconds: 30), (_) => _load());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([_api.get('/api/payments', query: _query), _api.get('/api/payments/summary')]);
      if (!mounted) return;
      setState(() {
        _result = PagedResult.fromJson(r[0] as Json, Payment.fromJson);
        _summary = FinanceSummary.fromJson(r[1] as Json);
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _exportCsv() async {
    try {
      final bytes = await _api.getBytes('/api/payments/export', query: {..._query, 'page': 1});
      if (mounted) await saveBytes(context, bytes, 'coachess-transactions.csv', 'csv', tr('CSV file'));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _financePdf() async {
    try {
      final j = await _api.get('/api/payments/report', query: {'from': _range.start, 'to': _range.end});
      if (!mounted) return;
      final bytes = await PdfReports.finance(FinanceReport.fromJson(j as Json), context.read<AuthState>().user!.fullName);
      await Printing.layoutPdf(onLayout: (_) async => bytes, name: 'coachess-finance.pdf');
      if (mounted) await saveBytes(context, bytes, 'coachess-finance-report.pdf', 'pdf', tr('PDF document'));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _details(Payment p) async {
    await showDialog(context: context, builder: (_) => _PaymentDialog(paymentId: p.id));
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    final s = _summary;
    return ListView(padding: const EdgeInsets.all(16), children: [
      if (s != null)
        Row(children: [
          Expanded(child: KpiCard(icon: Icons.euro, label: tr('Gross revenue (30 days)'), value: Fmt.money(s.grossLast30DaysCents), color: Colors.green)),
          Expanded(child: KpiCard(icon: Icons.hourglass_bottom, label: tr('Pending coach payouts'), value: Fmt.money(s.pendingPayoutsCents), color: Colors.orange)),
          Expanded(child: KpiCard(icon: Icons.account_balance, label: tr('Net platform commission (30 days)'), value: Fmt.money(s.netCommissionLast30DaysCents), color: Colors.indigo)),
          Expanded(child: KpiCard(icon: Icons.undo, label: tr('Refunded (30 days)'), value: Fmt.money(s.refundedLast30DaysCents), color: Colors.red)),
        ]),
      const SizedBox(height: 12),
      Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Wrap(spacing: 12, runSpacing: 12, crossAxisAlignment: WrapCrossAlignment.center, children: [
              SearchField(hint: tr('User, description or Stripe ID'), onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              DropdownFilter<PaymentPurpose>(label: tr('Service type'), value: _purpose, items: {null: tr('All services'), for (final p in PaymentPurpose.values) p: p.label}, onChanged: (v) {
                _purpose = v;
                _page = 1;
                _load();
              }),
              DropdownFilter<PaymentStatus>(label: tr('Status'), value: _status, items: {null: tr('All statuses'), for (final p in PaymentStatus.values) p: p.label}, onChanged: (v) {
                _status = v;
                _page = 1;
                _load();
              }),
              DateRangeButton(range: _range, onChanged: (r) {
                setState(() => _range = r);
                _page = 1;
                _load();
              }),
              OutlinedButton.icon(onPressed: _exportCsv, icon: const Icon(Icons.table_view), label: Text(tr('Export CSV'))),
              FilledButton.icon(onPressed: _financePdf, icon: const Icon(Icons.picture_as_pdf), label: Text(tr('Finance report (PDF)'))),
            ]),
            const SizedBox(height: 12),
            if (_result == null)
              const LoadingView()
            else if (_result!.items.isEmpty)
              EmptyView(message: tr('No transactions match the filters.'))
            else
              DataTable(columnSpacing: 16, columns: [
                DataColumn(label: Text('Stripe ID')),
                DataColumn(label: Text(tr('User'))),
                DataColumn(label: Text(tr('Service'))),
                DataColumn(label: Text(tr('Gross'))),
                DataColumn(label: Text(tr('Commission'))),
                DataColumn(label: Text(tr('Payout'))),
                DataColumn(label: Text(tr('Date'))),
                DataColumn(label: Text(tr('Status'))),
                DataColumn(label: Text(tr('Actions'))),
              ], rows: [
                for (final p in _result!.items)
                  DataRow(cells: [
                    DataCell(SizedBox(width: 150, child: Text(p.stripePaymentIntentId, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 12)))),
                    DataCell(Text(p.userName)),
                    DataCell(Text(p.purpose.label)),
                    DataCell(Text(Fmt.money(p.amountChargedCents > 0 ? p.amountChargedCents : p.amountCents, p.currency))),
                    DataCell(Text(Fmt.money(p.platformFeeCents, p.currency))),
                    DataCell(Text(p.payoutStatus == PayoutStatus.notApplicable ? '—' : '${Fmt.money(p.coachPayoutCents, p.currency)}\n${p.payoutStatus.label}', style: const TextStyle(fontSize: 12))),
                    DataCell(Text(Fmt.dateTime(p.createdAt))),
                    DataCell(StatusChip(p.status)),
                    DataCell(IconButton(tooltip: tr('Details and refund'), onPressed: () => _details(p), icon: const Icon(Icons.open_in_new))),
                  ]),
              ]),
            if (_result != null) PagerBar(page: _page, pageCount: _result!.pageCount, total: _result!.totalCount, onPage: (p) {
              _page = p;
              _load();
            }),
          ]),
        ),
      ),
    ]);
  }
}

class _PaymentDialog extends StatefulWidget {
  const _PaymentDialog({required this.paymentId});

  final int paymentId;

  @override
  State<_PaymentDialog> createState() => _PaymentDialogState();
}

class _PaymentDialogState extends State<_PaymentDialog> {
  Payment? _payment;
  final _form = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _reason = TextEditingController();
  bool _busy = false;
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/payments/${widget.paymentId}');
      final p = Payment.fromJson(j as Json);
      setState(() {
        _payment = p;
        _amount.text = ((p.amountChargedCents - p.refundedAmountCents) / 100).toStringAsFixed(2).replaceAll('.', ',');
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _refund() async {
    if (!_form.currentState!.validate()) return;
    final p = _payment!;
    final cents = Fmt.parseMoneyToCents(_amount.text)!;
    if (!await confirmAction(context,
        title: tr('Confirm refund'),
        message: tr('Refund {amount} to {user} via Stripe? This cannot be undone.', {'amount': Fmt.money(cents, p.currency), 'user': p.userName}),
        confirmLabel: tr('Refund'),
        destructive: true)) {
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await _api.post('/api/payments/${p.id}/refund', {'amountCents': cents, 'reason': _reason.text.trim()});
      if (mounted) showSuccess(context, tr('A refund of {amount} was issued via Stripe.', {'amount': Fmt.money(cents, p.currency)}));
      _reason.clear();
      await _load();
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _payout() async {
    final p = _payment!;
    if (!await confirmAction(context, title: tr('Coach payout'), message: tr('Mark the payout of {amount} to {coach} as done?', {'amount': Fmt.money(p.coachPayoutCents, p.currency), 'coach': p.coachName}))) return;
    try {
      await _api.post('/api/payments/${p.id}/payout');
      if (mounted) showSuccess(context, tr('The coach payout was recorded.'));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final p = _payment;
    return Dialog(
      child: SizedBox(
        width: 640,
        child: p == null
            ? const SizedBox(height: 200, child: LoadingView())
            : SingleChildScrollView(
                padding: const EdgeInsets.all(24),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  DialogHeader(tr('Transaction #{id}', {'id': p.id})),
                  InfoRow(icon: Icons.tag, label: 'Stripe PaymentIntent', value: p.stripePaymentIntentId),
                  InfoRow(icon: Icons.person_outline, label: tr('User'), value: p.userName),
                  InfoRow(icon: Icons.category_outlined, label: tr('Service'), value: '${p.purpose.label} – ${p.description}'),
                  InfoRow(icon: Icons.euro, label: tr('Catalogue price'), value: Fmt.money(p.amountCents, p.currency)),
                  InfoRow(icon: Icons.credit_card, label: tr('Actually charged'), value: Fmt.money(p.amountChargedCents, p.currency)),
                  InfoRow(icon: Icons.undo, label: tr('Refunded'), value: Fmt.money(p.refundedAmountCents, p.currency)),
                  InfoRow(icon: Icons.account_balance, label: tr('Platform commission'), value: Fmt.money(p.platformFeeCents, p.currency)),
                  if (p.coachName != null) InfoRow(icon: Icons.school_outlined, label: tr('Coach payout'), value: '${Fmt.money(p.coachPayoutCents, p.currency)} (${p.coachName}) – ${p.payoutStatus.label}'),
                  InfoRow(icon: Icons.event, label: tr('Created / paid'), value: '${Fmt.dateTime(p.createdAt)} / ${p.paidAt == null ? '—' : Fmt.dateTime(p.paidAt!)}'),
                  Row(children: [Text('${tr('Status')}: '), StatusChip(p.status)]),
                  if (p.refunds.isNotEmpty) ...[
                    SectionTitle(tr('Refund history')),
                    for (final r in p.refunds)
                      ListTile(
                        dense: true,
                        leading: const Icon(Icons.undo),
                        title: Text('${Fmt.money(r.amountCents, p.currency)} – ${r.reason}'),
                        subtitle: Text('${r.processedByName ?? tr('System')} · ${Fmt.dateTime(r.createdAt)}'),
                        trailing: StatusChip(r.status),
                      ),
                  ],
                  if (p.payoutStatus == PayoutStatus.pending) Padding(padding: const EdgeInsets.only(top: 12), child: OutlinedButton.icon(onPressed: _payout, icon: const Icon(Icons.payments_outlined), label: Text(tr('Mark the coach payout as done')))),
                  SectionTitle(tr('Refund|noun')),
                  if (!p.canRefund.allowed)
                    DisabledReason(reason: p.canRefund.reason ?? tr('A refund is not available.'))
                  else
                    Form(
                      key: _form,
                      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                        TextFormField(
                          controller: _amount,
                          decoration: InputDecoration(
                            labelText: tr('Amount to refund (EUR) *'),
                            helperText: tr('At most {amount} – based on the amount actually charged', {'amount': Fmt.money(p.amountChargedCents - p.refundedAmountCents, p.currency)}),
                            errorText: _error?.field('AmountCents'),
                          ),
                          validator: (v) => Validators.money(v, 1, p.amountChargedCents - p.refundedAmountCents, tr('Amount')),
                        ),
                        const SizedBox(height: 12),
                        TextFormField(controller: _reason, decoration: InputDecoration(labelText: tr('Reason *'), errorText: _error?.field('Reason')), validator: (v) => Validators.length(v, 5, 500, tr('Reason'))),
                        if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                        const SizedBox(height: 12),
                        FilledButton.icon(
                          style: FilledButton.styleFrom(backgroundColor: Theme.of(context).colorScheme.error),
                          onPressed: _busy ? null : _refund,
                          icon: const Icon(Icons.undo),
                          label: Text(tr('Issue refund')),
                        ),
                      ]),
                    ),
                ]),
              ),
      ),
    );
  }
}
