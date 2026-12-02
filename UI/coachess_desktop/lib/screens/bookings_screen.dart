import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class BookingsScreen extends StatefulWidget {
  const BookingsScreen({super.key});

  @override
  State<BookingsScreen> createState() => _BookingsScreenState();
}

class _BookingsScreenState extends State<BookingsScreen> {
  @override
  Widget build(BuildContext context) => const DefaultTabController(
        length: 2,
        child: Column(children: [
          TabBar(tabs: [Tab(text: 'Individualni treninzi'), Tab(text: 'Grupne sesije')]),
          Expanded(child: TabBarView(children: [_BookingsTab(), _GroupSessionsTab()])),
        ]),
      );
}

class _BookingsTab extends StatefulWidget {
  const _BookingsTab();

  @override
  State<_BookingsTab> createState() => _BookingsTabState();
}

class _BookingsTabState extends State<_BookingsTab> {
  String _search = '';
  BookingStatus? _status;
  int _page = 1;
  PagedResult<Booking>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/bookings', query: {'search': _search, 'status': _status, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, Booking.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _cancel(Booking b) async {
    final reason = await askReason(context, title: 'Otkazivanje treninga', hint: 'Razlog se šalje polazniku; plaćeni iznos se refundira.', confirmLabel: 'Otkaži trening');
    if (reason == null) return;
    try {
      await _api.post('/api/bookings/${b.id}/cancel', {'reason': reason});
      if (mounted) showSuccess(context, 'Trening je otkazan, polaznik je obaviješten.');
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
              SearchField(hint: 'Trener, polaznik ili fokus', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(width: 12),
              DropdownFilter<BookingStatus>(label: 'Status', value: _status, items: {null: 'Svi', for (final s in BookingStatus.values) s: s.label}, onChanged: (v) {
                _status = v;
                _page = 1;
                _load();
              }),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema rezervacija.')
                      : SingleChildScrollView(
                          child: DataTable(columns: const [
                            DataColumn(label: Text('Trener')),
                            DataColumn(label: Text('Polaznik')),
                            DataColumn(label: Text('Termin')),
                            DataColumn(label: Text('Format')),
                            DataColumn(label: Text('Cijena')),
                            DataColumn(label: Text('Plaćeno')),
                            DataColumn(label: Text('Status')),
                            DataColumn(label: Text('Akcije')),
                          ], rows: [
                            for (final b in _result!.items)
                              DataRow(cells: [
                                DataCell(Text('${b.coachTitleCode ?? ''} ${b.coachName}'.trim())),
                                DataCell(Text(b.studentName)),
                                DataCell(Text('${Fmt.dateTime(b.startsAt)} (${b.durationMinutes} min)')),
                                DataCell(Text(b.format.label)),
                                DataCell(Text(Fmt.money(b.priceCents))),
                                DataCell(Icon(b.isPaid ? Icons.check_circle : Icons.remove_circle_outline, color: b.isPaid ? Colors.green : Colors.grey)),
                                DataCell(Tooltip(message: b.cancellationReason ?? '', child: StatusChip(b.status))),
                                DataCell(IconButton(
                                  tooltip: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed ? 'Otkaži uz razlog' : 'Završene ili otkazane rezervacije se ne mogu otkazati',
                                  onPressed: b.status == BookingStatus.pending || b.status == BookingStatus.confirmed ? () => _cancel(b) : null,
                                  icon: const Icon(Icons.cancel_outlined),
                                )),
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
      );
}

class _GroupSessionsTab extends StatefulWidget {
  const _GroupSessionsTab();

  @override
  State<_GroupSessionsTab> createState() => _GroupSessionsTabState();
}

class _GroupSessionsTabState extends State<_GroupSessionsTab> {
  String _search = '';
  bool _upcomingOnly = false;
  int _page = 1;
  PagedResult<GroupSession>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/group-sessions', query: {'search': _search, 'upcomingOnly': _upcomingOnly, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, GroupSession.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _cancel(GroupSession s) async {
    final reason = await askReason(context, title: 'Otkazivanje grupne sesije', hint: 'Razlog se šalje svim učesnicima; plaćena mjesta se refundiraju.', confirmLabel: 'Otkaži sesiju');
    if (reason == null) return;
    try {
      await _api.post('/api/group-sessions/${s.id}/cancel', {'reason': reason});
      if (mounted) showSuccess(context, 'Sesija je otkazana, učesnici su obaviješteni.');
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
              SearchField(hint: 'Naziv sesije ili trener', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(width: 12),
              FilterChip(label: const Text('Samo nadolazeće'), selected: _upcomingOnly, onSelected: (v) {
                setState(() => _upcomingOnly = v);
                _page = 1;
                _load();
              }),
            ]),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema grupnih sesija.')
                      : ListView(children: [
                          for (final s in _result!.items)
                            ListTile(
                              title: Text(s.title),
                              subtitle: Text('${s.coachName} · ${Fmt.dateTime(s.startsAt)} · ${s.level.label} · ${s.takenSeats}/${s.capacity} mjesta · ${Fmt.money(s.pricePerSeatCents)}'),
                              trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                                StatusChip(s.status),
                                IconButton(
                                  tooltip: s.status == GroupSessionStatus.scheduled ? 'Otkaži uz razlog' : 'Sesija više nije zakazana',
                                  onPressed: s.status == GroupSessionStatus.scheduled ? () => _cancel(s) : null,
                                  icon: const Icon(Icons.cancel_outlined),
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
      );
}
