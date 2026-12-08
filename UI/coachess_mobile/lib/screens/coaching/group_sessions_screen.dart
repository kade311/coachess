import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../widgets/stripe_checkout.dart';

class GroupSessionsScreen extends StatefulWidget {
  const GroupSessionsScreen({super.key});

  @override
  State<GroupSessionsScreen> createState() => _GroupSessionsScreenState();
}

class _GroupSessionsScreenState extends State<GroupSessionsScreen> {
  DifficultyLevel? _level;
  late final PagedLoader<GroupSession> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/group-sessions', query: {'level': _level, 'upcomingOnly': true, 'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, GroupSession.fromJson);
  });

  @override
  void initState() {
    super.initState();
    _loader.reload();
  }

  @override
  void dispose() {
    _loader.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Grupne sesije')),
        body: Column(children: [
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.all(8),
            child: Row(children: [
              ChoiceChip(label: const Text('Svi nivoi'), selected: _level == null, onSelected: (_) {
                setState(() => _level = null);
                _loader.reload();
              }),
              for (final l in DifficultyLevel.values)
                Padding(
                  padding: const EdgeInsets.only(left: 8),
                  child: ChoiceChip(label: Text(l.label), selected: _level == l, onSelected: (_) {
                    setState(() => _level = l);
                    _loader.reload();
                  }),
                ),
            ]),
          ),
          Expanded(
            child: ListenableBuilder(
              listenable: _loader,
              builder: (context, _) {
                if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
                if (_loader.items.isEmpty) return const EmptyView(message: 'Nema nadolazećih grupnih sesija.');
                return RefreshIndicator(
                  onRefresh: _loader.reload,
                  child: ListView(padding: const EdgeInsets.all(12), children: [
                    for (final s in _loader.items) GroupSessionCard(session: s, onChanged: _loader.reload),
                    if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: const Text('Učitaj još')),
                  ]),
                );
              },
            ),
          ),
        ]),
      );
}

class GroupSessionCard extends StatefulWidget {
  const GroupSessionCard({super.key, required this.session, required this.onChanged});

  final GroupSession session;
  final Future<void> Function() onChanged;

  @override
  State<GroupSessionCard> createState() => _GroupSessionCardState();
}

class _GroupSessionCardState extends State<GroupSessionCard> {
  bool _busy = false;

  Future<void> _enroll() async {
    final s = widget.session;
    if (!await confirmAction(context, title: 'Rezervacija mjesta', message: '${s.title}\n${Fmt.dateTime(s.startsAt)}\nCijena: ${s.pricePerSeatCents == 0 ? 'besplatno' : Fmt.money(s.pricePerSeatCents)}', confirmLabel: 'Rezerviši') || !mounted) return;
    setState(() => _busy = true);
    try {
      final enrollment = Enrollment.fromJson(await context.read<ApiClient>().post('/api/group-sessions/${s.id}/enroll') as Json);
      if (!mounted) return;
      if (enrollment.status == BookingStatus.pending) {
        await StripeCheckout.pay(context, purpose: PaymentPurpose.groupSession, referenceId: enrollment.id);
      } else {
        showSuccess(context, 'Prijavljeni ste na sesiju "${s.title}".');
      }
      await widget.onChanged();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _pay() async {
    await StripeCheckout.pay(context, purpose: PaymentPurpose.groupSession, referenceId: widget.session.myEnrollmentId!);
    await widget.onChanged();
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.session;
    final status = s.myEnrollmentStatus;
    final active = status == BookingStatus.pending || status == BookingStatus.confirmed || status == BookingStatus.completed;
    final reason = active
        ? (status == BookingStatus.pending ? 'Mjesto je rezervisano – potvrdite ga plaćanjem.' : 'Već ste prijavljeni na ovu sesiju.')
        : s.remainingSeats <= 0
            ? 'Nema slobodnih mjesta.'
            : null;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            Expanded(child: Text(s.title, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16))),
            Chip(label: Text(s.level.label), visualDensity: VisualDensity.compact),
          ]),
          Text('${s.coachTitleCode ?? ''} ${s.coachName}'.trim()),
          const SizedBox(height: 4),
          Row(children: [
            const Icon(Icons.event, size: 16),
            Text(' ${Fmt.dateTime(s.startsAt)} · ${s.durationMinutes} min'),
          ]),
          const SizedBox(height: 8),
          LinearProgressIndicator(value: s.capacity == 0 ? 0 : s.takenSeats / s.capacity),
          const SizedBox(height: 4),
          Text('${s.takenSeats} popunjeno · ${s.remainingSeats} slobodno · ${s.pricePerSeatCents == 0 ? 'besplatno' : '${Fmt.money(s.pricePerSeatCents)} po mjestu'}'),
          const SizedBox(height: 8),
          Row(children: [
            if (status != null) StatusChip(status),
            if (s.isPaid) const Padding(padding: EdgeInsets.only(left: 8), child: Chip(label: Text('Plaćeno'), avatar: Icon(Icons.check, size: 16))),
            const Spacer(),
            if (status == BookingStatus.pending && !s.isPaid)
              FilledButton(onPressed: _busy ? null : _pay, child: const Text('Plati'))
            else
              FilledButton(onPressed: _busy || reason != null ? null : _enroll, child: const Text('Rezerviši mjesto')),
          ]),
          if (reason != null) DisabledReason(reason: reason),
        ]),
      ),
    );
  }
}
