import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/stripe_checkout.dart';

class TournamentsScreen extends StatelessWidget {
  const TournamentsScreen({super.key});

  @override
  Widget build(BuildContext context) => const DefaultTabController(
        length: 3,
        child: Scaffold(
          appBar: _TournamentsAppBar(),
          body: TabBarView(children: [
            _TournamentList(query: {'status': 'open'}),
            _TournamentList(query: {'mineOnly': true}),
            _TournamentList(query: {'completedOnly': true}),
          ]),
        ),
      );
}

class _TournamentsAppBar extends StatelessWidget implements PreferredSizeWidget {
  const _TournamentsAppBar();

  @override
  Size get preferredSize => const Size.fromHeight(kToolbarHeight + kTextTabBarHeight);

  @override
  Widget build(BuildContext context) => AppBar(
        title: Text(tr('Tournaments')),
        bottom: TabBar(tabs: [Tab(text: tr('Open|tournaments')), Tab(text: tr('My registrations')), Tab(text: tr('Finished|tournaments'))]),
      );
}

class _TournamentList extends StatefulWidget {
  const _TournamentList({required this.query});

  final Map<String, dynamic> query;

  @override
  State<_TournamentList> createState() => _TournamentListState();
}

class _TournamentListState extends State<_TournamentList> {
  late final PagedLoader<Tournament> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/tournaments', query: {...widget.query, 'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, Tournament.fromJson);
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
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: _loader,
        builder: (context, _) {
          if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
          if (_loader.items.isEmpty) return EmptyView(message: tr('No tournaments in this category.'));
          return RefreshIndicator(
            onRefresh: _loader.reload,
            child: ListView(padding: const EdgeInsets.all(12), children: [
              for (final t in _loader.items)
                Card(
                  clipBehavior: Clip.antiAlias,
                  child: InkWell(
                    onTap: () async {
                      await showModalBottomSheet(context: context, isScrollControlled: true, builder: (_) => TournamentDetailsSheet(tournamentId: t.id));
                      await _loader.reload();
                    },
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      AuthImage(fileId: t.imageFileId, width: double.infinity, height: 120),
                      Padding(
                        padding: const EdgeInsets.all(12),
                        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                          Row(children: [
                            Expanded(child: Text(t.name, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16))),
                            StatusChip(t.status),
                          ]),
                          Text('${t.formatName} · ${t.timeControlName} · ${tr('{n} rounds', {'n': t.rounds})}'),
                          Text('${Fmt.dateTime(t.startsAt)} · ${tr('{n}/{max} players · {free} free', {'n': t.registeredPlayers, 'max': t.maxPlayers, 'free': t.freeSpots})}'),
                          Text(t.entryFeeCents == 0 ? tr('No entry fee') : tr('Entry fee: {fee}', {'fee': Fmt.money(t.entryFeeCents)}), style: TextStyle(color: Theme.of(context).colorScheme.primary)),
                          if (t.myRegistrationStatus != null) Padding(padding: const EdgeInsets.only(top: 6), child: Row(children: [Text('${tr('My registration')}: '), StatusChip(t.myRegistrationStatus!)])),
                        ]),
                      ),
                    ]),
                  ),
                ),
              if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: Text(tr('Load more'))),
            ]),
          );
        },
      );
}

class TournamentDetailsSheet extends StatefulWidget {
  const TournamentDetailsSheet({super.key, required this.tournamentId});

  final int tournamentId;

  @override
  State<TournamentDetailsSheet> createState() => _TournamentDetailsSheetState();
}

class _TournamentDetailsSheetState extends State<TournamentDetailsSheet> {
  Tournament? _t;
  bool _busy = false;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/tournaments/${widget.tournamentId}');
      setState(() => _t = Tournament.fromJson(j as Json));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _register() async {
    final t = _t!;
    if (!await confirmAction(context, title: tr('Tournament registration'), message: '${t.name}\n${t.entryFeeCents == 0 ? tr('No entry fee') : tr('Entry fee: {fee}', {'fee': Fmt.money(t.entryFeeCents)})}', confirmLabel: tr('Register me'))) return;
    setState(() => _busy = true);
    try {
      final updated = Tournament.fromJson(await _api.post('/api/tournaments/${t.id}/register') as Json);
      if (updated.myRegistrationStatus == BookingStatus.pending && updated.myRegistrationId != null && mounted) {
        await StripeCheckout.pay(context, purpose: PaymentPurpose.tournament, referenceId: updated.myRegistrationId!);
      } else if (mounted) {
        showSuccess(context, tr('You are registered for the tournament "{name}".', {'name': t.name}));
      }
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _pay() async {
    await StripeCheckout.pay(context, purpose: PaymentPurpose.tournament, referenceId: _t!.myRegistrationId!);
    await _load();
  }

  Future<void> _cancel() async {
    final t = _t!;
    if (!await confirmAction(context, title: tr('Cancel registration'), message: '${tr('Cancel your registration for "{name}"?', {'name': t.name})} ${t.isPaid ? tr('The paid entry fee will be refunded.') : ''}', confirmLabel: tr('Cancel registration'), destructive: true)) return;
    try {
      await _api.post('/api/tournaments/registrations/${t.myRegistrationId}/cancel', {});
      if (mounted) showSuccess(context, tr('The registration was cancelled.'));
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = _t;
    return SafeArea(
      child: SizedBox(
        height: MediaQuery.of(context).size.height * 0.8,
        child: t == null
            ? const LoadingView()
            : ListView(padding: const EdgeInsets.all(16), children: [
                Row(children: [
                  Expanded(child: Text(t.name, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.bold))),
                  IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close)),
                ]),
                AuthImage(fileId: t.imageFileId, width: double.infinity, height: 150),
                const SizedBox(height: 12),
                if (t.description != null) Text(t.description!),
                const SizedBox(height: 12),
                InfoRow(icon: Icons.grid_view, label: tr('Format'), value: t.formatName),
                InfoRow(icon: Icons.timer_outlined, label: tr('Time control'), value: t.timeControlName),
                InfoRow(icon: Icons.repeat, label: tr('Rounds'), value: '${t.rounds}'),
                InfoRow(icon: Icons.event, label: tr('Start'), value: Fmt.dateTime(t.startsAt)),
                InfoRow(icon: Icons.event_busy, label: tr('Registration deadline'), value: Fmt.dateTime(t.registrationDeadline)),
                InfoRow(icon: Icons.people, label: tr('Registered'), value: tr('{n}/{max} ({free} spots left)', {'n': t.registeredPlayers, 'max': t.maxPlayers, 'free': t.freeSpots})),
                InfoRow(icon: Icons.euro, label: tr('Entry fee'), value: t.entryFeeCents == 0 ? tr('No entry fee') : Fmt.money(t.entryFeeCents)),
                InfoRow(icon: Icons.emoji_events, label: tr('Prize fund'), value: Fmt.money(t.prizeFundCents)),
                if (t.isPremiumFreeEntry) InfoRow(icon: Icons.workspace_premium, label: tr('Premium'), value: tr('Free entry for Premium members')),
                const SizedBox(height: 16),
                if (t.myRegistrationStatus != null) Wrap(crossAxisAlignment: WrapCrossAlignment.center, spacing: 8, children: [Text('${tr('My registration')}: '), StatusChip(t.myRegistrationStatus!), if (t.isPaid) Chip(label: Text(tr('Paid')))]),
                const SizedBox(height: 12),
                if (t.myRegistrationStatus == BookingStatus.pending && !t.isPaid)
                  FilledButton.icon(onPressed: _pay, icon: const Icon(Icons.credit_card), label: Text(tr('Pay the entry fee')))
                else
                  FilledButton(onPressed: _busy || !t.canRegister.allowed ? null : _register, child: Text(tr('Register'))),
                if (!t.canRegister.allowed && t.myRegistrationStatus != BookingStatus.pending) DisabledReason(reason: t.canRegister.reason ?? ''),
                if (t.myRegistrationStatus == BookingStatus.pending || t.myRegistrationStatus == BookingStatus.confirmed)
                  TextButton(onPressed: _cancel, child: Text(tr('Cancel registration'))),
              ]),
      ),
    );
  }
}
