import 'package:coachess_core/coachess_core.dart';
import 'package:fl_chart/fl_chart.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class DashboardScreen extends StatefulWidget {
  const DashboardScreen({super.key, required this.onOpenVerification, required this.onOpenTransactions});

  final VoidCallback onOpenVerification;
  final VoidCallback onOpenTransactions;

  @override
  State<DashboardScreen> createState() => _DashboardScreenState();
}

class _DashboardScreenState extends State<DashboardScreen> {
  late Future<Dashboard> _future;
  int _months = 6;

  @override
  void initState() {
    super.initState();
    _load();
  }

  void _load() => _future = context.read<ApiClient>().get('/api/dashboard', query: {'months': _months}).then((j) => Dashboard.fromJson(j as Json));

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<Dashboard>(
      future: _future,
      builder: (context, snapshot) {
        if (snapshot.hasError) return ErrorView(message: snapshot.error.toString(), onRetry: () => setState(_load));
        if (!snapshot.hasData) return const LoadingView();
        final d = snapshot.data!;
        return ListView(padding: const EdgeInsets.all(24), children: [
          Row(children: [
            Expanded(child: KpiCard(icon: Icons.people, label: 'Aktivni korisnici (30 dana)', value: '${d.activeUsers}')),
            Expanded(child: KpiCard(icon: Icons.verified, label: 'Verificirani treneri', value: '${d.verifiedCoaches}', color: Colors.indigo)),
            Expanded(child: KpiCard(icon: Icons.euro, label: 'Prihod ovog mjeseca', value: Fmt.money(d.monthlyRevenueCents), color: Colors.green)),
            Expanded(child: KpiCard(icon: Icons.emoji_events, label: 'Aktivni turniri', value: '${d.activeTournaments}', color: Colors.orange)),
          ]),
          const SizedBox(height: 16),
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Expanded(
              flex: 3,
              child: Card(
                child: Padding(
                  padding: const EdgeInsets.all(20),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Row(children: [
                      Text('Aktivnost i prihod', style: Theme.of(context).textTheme.titleMedium),
                      const Spacer(),
                      SegmentedButton<int>(
                        segments: const [ButtonSegment(value: 3, label: Text('3 mj.')), ButtonSegment(value: 6, label: Text('6 mj.')), ButtonSegment(value: 12, label: Text('12 mj.'))],
                        selected: {_months},
                        onSelectionChanged: (s) => setState(() {
                          _months = s.first;
                          _load();
                        }),
                      ),
                    ]),
                    const SizedBox(height: 16),
                    SizedBox(height: 240, child: _ActivityChart(points: d.activity)),
                    const SizedBox(height: 8),
                    const Wrap(spacing: 16, children: [
                      _Legend(color: Colors.indigo, text: 'Novi korisnici'),
                      _Legend(color: Colors.teal, text: 'Riješene zagonetke (÷10)'),
                      _Legend(color: Colors.orange, text: 'Odigrane partije'),
                    ]),
                    const SizedBox(height: 16),
                    SizedBox(height: 160, child: _RevenueChart(points: d.activity)),
                  ]),
                ),
              ),
            ),
            const SizedBox(width: 16),
            Expanded(
              flex: 2,
              child: Card(
                child: Padding(
                  padding: const EdgeInsets.all(20),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Row(children: [
                      Text('Verifikacije na čekanju (${d.pendingVerifications})', style: Theme.of(context).textTheme.titleMedium),
                      const Spacer(),
                      TextButton(onPressed: widget.onOpenVerification, child: const Text('Sve')),
                    ]),
                    if (d.pendingCoaches.isEmpty) const EmptyView(message: 'Nema prijava na čekanju.'),
                    for (final c in d.pendingCoaches)
                      ListTile(
                        contentPadding: EdgeInsets.zero,
                        leading: AuthImage(fileId: c.profileImageId, circle: true, size: 40, fallbackText: c.fullName),
                        title: Text('${c.fideTitleCode ?? ''} ${c.fullName}'.trim()),
                        subtitle: Text('FIDE ${c.fideRating} · prijava ${Fmt.date(c.submittedAt)}'),
                        trailing: StatusChip(c.status),
                        onTap: widget.onOpenVerification,
                      ),
                  ]),
                ),
              ),
            ),
          ]),
          const SizedBox(height: 16),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Row(children: [
                  Text('Posljednje Stripe transakcije', style: Theme.of(context).textTheme.titleMedium),
                  const Spacer(),
                  TextButton(onPressed: widget.onOpenTransactions, child: const Text('Sve transakcije')),
                ]),
                DataTable(columns: const [
                  DataColumn(label: Text('Korisnik')),
                  DataColumn(label: Text('Usluga')),
                  DataColumn(label: Text('Iznos')),
                  DataColumn(label: Text('Datum')),
                  DataColumn(label: Text('Status')),
                ], rows: [
                  for (final p in d.latestTransactions)
                    DataRow(cells: [
                      DataCell(Text(p.userName)),
                      DataCell(Text(p.purpose.label)),
                      DataCell(Text(Fmt.money(p.amountChargedCents > 0 ? p.amountChargedCents : p.amountCents, p.currency))),
                      DataCell(Text(Fmt.dateTime(p.createdAt))),
                      DataCell(StatusChip(p.status)),
                    ]),
                ]),
              ]),
            ),
          ),
        ]);
      },
    );
  }
}

class _Legend extends StatelessWidget {
  const _Legend({required this.color, required this.text});

  final Color color;
  final String text;

  @override
  Widget build(BuildContext context) => Row(mainAxisSize: MainAxisSize.min, children: [
        Container(width: 12, height: 12, color: color),
        const SizedBox(width: 6),
        Text(text, style: const TextStyle(fontSize: 12)),
      ]);
}

class _ActivityChart extends StatelessWidget {
  const _ActivityChart({required this.points});

  final List<({String period, int newUsers, int puzzleAttempts, int gamesPlayed, int revenueCents})> points;

  LineChartBarData _line(List<double> values, Color color) => LineChartBarData(
        spots: [for (var i = 0; i < values.length; i++) FlSpot(i.toDouble(), values[i])],
        isCurved: true,
        color: color,
        barWidth: 3,
        dotData: const FlDotData(show: true),
      );

  @override
  Widget build(BuildContext context) => LineChart(LineChartData(
        minY: 0,
        gridData: const FlGridData(drawVerticalLine: false),
        borderData: FlBorderData(show: false),
        titlesData: FlTitlesData(
          topTitles: const AxisTitles(sideTitles: SideTitles(showTitles: false)),
          rightTitles: const AxisTitles(sideTitles: SideTitles(showTitles: false)),
          leftTitles: const AxisTitles(sideTitles: SideTitles(showTitles: true, reservedSize: 40)),
          bottomTitles: AxisTitles(
            sideTitles: SideTitles(
              showTitles: true,
              interval: 1,
              getTitlesWidget: (value, meta) {
                final i = value.toInt();
                return i >= 0 && i < points.length ? Padding(padding: const EdgeInsets.only(top: 6), child: Text(points[i].period, style: const TextStyle(fontSize: 11))) : const SizedBox.shrink();
              },
            ),
          ),
        ),
        lineBarsData: [
          _line(points.map((p) => p.newUsers.toDouble()).toList(), Colors.indigo),
          _line(points.map((p) => p.puzzleAttempts / 10).toList(), Colors.teal),
          _line(points.map((p) => p.gamesPlayed.toDouble()).toList(), Colors.orange),
        ],
      ));
}

class _RevenueChart extends StatelessWidget {
  const _RevenueChart({required this.points});

  final List<({String period, int newUsers, int puzzleAttempts, int gamesPlayed, int revenueCents})> points;

  @override
  Widget build(BuildContext context) => BarChart(BarChartData(
        gridData: const FlGridData(drawVerticalLine: false),
        borderData: FlBorderData(show: false),
        titlesData: FlTitlesData(
          topTitles: const AxisTitles(sideTitles: SideTitles(showTitles: false)),
          rightTitles: const AxisTitles(sideTitles: SideTitles(showTitles: false)),
          leftTitles: AxisTitles(
            sideTitles: SideTitles(showTitles: true, reservedSize: 56, getTitlesWidget: (value, meta) => Text('${value.toInt()} €', style: const TextStyle(fontSize: 10))),
          ),
          bottomTitles: AxisTitles(
            sideTitles: SideTitles(
              showTitles: true,
              getTitlesWidget: (value, meta) {
                final i = value.toInt();
                return i >= 0 && i < points.length ? Text(points[i].period, style: const TextStyle(fontSize: 11)) : const SizedBox.shrink();
              },
            ),
          ),
        ),
        barGroups: [
          for (var i = 0; i < points.length; i++)
            BarChartGroupData(x: i, barRods: [BarChartRodData(toY: points[i].revenueCents / 100, color: Colors.green, width: 22, borderRadius: BorderRadius.circular(4))]),
        ],
      ));
}
