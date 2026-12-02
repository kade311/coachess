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
        title: const Text('Turniri'),
        bottom: const TabBar(tabs: [Tab(text: 'Otvoreni'), Tab(text: 'Moje prijave'), Tab(text: 'Završeni')]),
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
          if (_loader.items.isEmpty) return const EmptyView(message: 'Nema turnira u ovoj kategoriji.');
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
                          Text('${t.formatName} · ${t.timeControlName} · ${t.rounds} kola'),
                          Text('${Fmt.dateTime(t.startsAt)} · ${t.registeredPlayers}/${t.maxPlayers} igrača · ${t.freeSpots} slobodno'),
                          Text(t.entryFeeCents == 0 ? 'Bez kotizacije' : 'Kotizacija: ${Fmt.money(t.entryFeeCents)}', style: TextStyle(color: Theme.of(context).colorScheme.primary)),
                          if (t.myRegistrationStatus != null) Padding(padding: const EdgeInsets.only(top: 6), child: Row(children: [const Text('Moja prijava: '), StatusChip(t.myRegistrationStatus!)])),
                        ]),
                      ),
                    ]),
                  ),
                ),
              if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: const Text('Učitaj još')),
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
    if (!await confirmAction(context, title: 'Registracija na turnir', message: '${t.name}\n${t.entryFeeCents == 0 ? 'Bez kotizacije.' : 'Kotizacija: ${Fmt.money(t.entryFeeCents)}'}', confirmLabel: 'Registruj me')) return;
    setState(() => _busy = true);
    try {
      final updated = Tournament.fromJson(await _api.post('/api/tournaments/${t.id}/register') as Json);
      if (updated.myRegistrationStatus == BookingStatus.pending && updated.myRegistrationId != null && mounted) {
        await StripeCheckout.pay(context, purpose: PaymentPurpose.tournament, referenceId: updated.myRegistrationId!);
      } else if (mounted) {
        showSuccess(context, 'Registrovani ste na turnir "${t.name}".');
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
    if (!await confirmAction(context, title: 'Otkazivanje registracije', message: 'Otkazati registraciju na "${t.name}"? ${t.isPaid ? 'Plaćena kotizacija biće vraćena.' : ''}', confirmLabel: 'Otkaži registraciju', destructive: true)) return;
    try {
      await _api.post('/api/tournaments/registrations/${t.myRegistrationId}/cancel', {});
      if (mounted) showSuccess(context, 'Registracija je otkazana.');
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
                InfoRow(icon: Icons.grid_view, label: 'Format', value: t.formatName),
                InfoRow(icon: Icons.timer_outlined, label: 'Vremenska kontrola', value: t.timeControlName),
                InfoRow(icon: Icons.repeat, label: 'Broj kola', value: '${t.rounds}'),
                InfoRow(icon: Icons.event, label: 'Početak', value: Fmt.dateTime(t.startsAt)),
                InfoRow(icon: Icons.event_busy, label: 'Rok za prijave', value: Fmt.dateTime(t.registrationDeadline)),
                InfoRow(icon: Icons.people, label: 'Prijavljeni', value: '${t.registeredPlayers}/${t.maxPlayers} (${t.freeSpots} slobodnih mjesta)'),
                InfoRow(icon: Icons.euro, label: 'Kotizacija', value: t.entryFeeCents == 0 ? 'Bez kotizacije' : Fmt.money(t.entryFeeCents)),
                InfoRow(icon: Icons.emoji_events, label: 'Nagradni fond', value: Fmt.money(t.prizeFundCents)),
                if (t.isPremiumFreeEntry) const InfoRow(icon: Icons.workspace_premium, label: 'Premium', value: 'Besplatan ulaz za Premium članove'),
                const SizedBox(height: 16),
                if (t.myRegistrationStatus != null) Row(children: [const Text('Moja prijava: '), StatusChip(t.myRegistrationStatus!), if (t.isPaid) const Padding(padding: EdgeInsets.only(left: 8), child: Chip(label: Text('Plaćeno')))]),
                const SizedBox(height: 12),
                if (t.myRegistrationStatus == BookingStatus.pending && !t.isPaid)
                  FilledButton.icon(onPressed: _pay, icon: const Icon(Icons.credit_card), label: const Text('Plati kotizaciju'))
                else
                  FilledButton(onPressed: _busy || !t.canRegister.allowed ? null : _register, child: const Text('Registruj se')),
                if (!t.canRegister.allowed && t.myRegistrationStatus != BookingStatus.pending) DisabledReason(reason: t.canRegister.reason ?? ''),
                if (t.myRegistrationStatus == BookingStatus.pending || t.myRegistrationStatus == BookingStatus.confirmed)
                  TextButton(onPressed: _cancel, child: const Text('Otkaži registraciju')),
              ]),
      ),
    );
  }
}
