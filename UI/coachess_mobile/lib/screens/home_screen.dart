import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'coaching/coach_profile_screen.dart';
import 'learn/content_screens.dart';
import 'learn/puzzle_solver_screen.dart';
import 'social/clubs_screen.dart';
import 'social/friends_screen.dart';
import 'tournaments_screen.dart';

class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key, required this.onNavigate});

  final ValueChanged<int> onNavigate;

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  RecommendedPuzzle? _recommendation;
  List<CoachListItem> _coaches = [];
  List<RecommendedContent> _content = [];
  ApiException? _error;
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final r = await Future.wait([
        api.get('/api/recommendations/puzzles', query: {'count': 1}),
        api.get('/api/coaches', query: {'pageSize': 6}),
        api.get('/api/recommendations/content', query: {'count': 4}),
      ]);
      setState(() {
        final recs = (r[0] as List).map((e) => RecommendedPuzzle.fromJson(e as Json)).toList();
        _recommendation = recs.isEmpty ? null : recs.first;
        _coaches = PagedResult.fromJson(r[1] as Json, CoachListItem.fromJson).items;
        _content = (r[2] as List).map((e) => RecommendedContent.fromJson(e as Json)).toList();
      });
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    return Scaffold(
      appBar: AppBar(title: Text('Zdravo, ${user.firstName}!'), actions: [
        Padding(
          padding: const EdgeInsets.only(right: 12),
          child: Chip(avatar: const Icon(Icons.trending_up, size: 18), label: Text('${user.rating}')),
        ),
      ]),
      body: RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          if (_loading && _recommendation == null) const LoadingView(),
          if (_error != null) ErrorView(message: _error!.message, onRetry: _load),
          if (_recommendation != null) _RecommendationCard(recommendation: _recommendation!, onDone: _load),
          const SectionTitle('Brze akcije'),
          Row(children: [
            _QuickAction(icon: Icons.person_search, label: 'Find a coach', onTap: () => widget.onNavigate(1)),
            _QuickAction(icon: Icons.bolt, label: 'Compete live', onTap: () => widget.onNavigate(3)),
            _QuickAction(icon: Icons.menu_book, label: 'Courses & drills', onTap: () => widget.onNavigate(2)),
            _QuickAction(icon: Icons.emoji_events, label: 'Turniri', onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const TournamentsScreen()))),
          ]),
          SectionTitle('Popularni treneri', trailing: TextButton(onPressed: () => widget.onNavigate(1), child: const Text('Svi'))),
          SizedBox(
            height: 170,
            child: ListView(scrollDirection: Axis.horizontal, children: [
              for (final c in _coaches)
                SizedBox(
                  width: 140,
                  child: Card(
                    child: InkWell(
                      onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => CoachProfileScreen(coachId: c.id))),
                      child: Padding(
                        padding: const EdgeInsets.all(10),
                        child: Column(children: [
                          AuthImage(fileId: c.profileImageId, circle: true, size: 56, fallbackText: c.fullName),
                          const SizedBox(height: 6),
                          Text('${c.fideTitleCode ?? ''} ${c.fullName}'.trim(), maxLines: 2, textAlign: TextAlign.center, style: const TextStyle(fontWeight: FontWeight.w600)),
                          Text(c.specializationName, style: const TextStyle(fontSize: 12)),
                          Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                            const Icon(Icons.star, size: 14, color: Colors.amber),
                            Text(' ${c.averageRating.toStringAsFixed(1)}', style: const TextStyle(fontSize: 12)),
                          ]),
                        ]),
                      ),
                    ),
                  ),
                ),
            ]),
          ),
          if (_content.isNotEmpty) ...[
            const SectionTitle('Lekcije za tebe'),
            for (final c in _content)
              Card(
                child: ListTile(
                  leading: AuthImage(fileId: c.imageFileId, width: 72, height: 44),
                  title: Text(c.title),
                  subtitle: Text(c.reason, maxLines: 2, overflow: TextOverflow.ellipsis),
                  trailing: Icon(c.isLocked ? Icons.lock : (c.contentType == 'Video' ? Icons.play_circle_outline : Icons.menu_book)),
                  onTap: () => openRecommendedContent(context, c),
                ),
              ),
          ],
          const SectionTitle('Zajednica'),
          Row(children: [
            Expanded(
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.people),
                  title: const Text('Friends'),
                  onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const FriendsScreen())),
                ),
              ),
            ),
            Expanded(
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.groups),
                  title: const Text('Clubs'),
                  onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const ClubsScreen())),
                ),
              ),
            ),
          ]),
        ]),
      ),
    );
  }
}

class _QuickAction extends StatelessWidget {
  const _QuickAction({required this.icon, required this.label, required this.onTap});

  final IconData icon;
  final String label;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Expanded(
        child: Card(
          child: InkWell(
            onTap: onTap,
            child: Padding(
              padding: const EdgeInsets.symmetric(vertical: 12, horizontal: 4),
              child: Column(children: [
                Icon(icon, color: Theme.of(context).colorScheme.primary),
                const SizedBox(height: 4),
                Text(label, textAlign: TextAlign.center, style: const TextStyle(fontSize: 11)),
              ]),
            ),
          ),
        ),
      );
}

class _RecommendationCard extends StatelessWidget {
  const _RecommendationCard({required this.recommendation, required this.onDone});

  final RecommendedPuzzle recommendation;
  final VoidCallback onDone;

  @override
  Widget build(BuildContext context) {
    final p = recommendation.puzzle;
    return Card(
      color: Theme.of(context).colorScheme.primaryContainer,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            const Icon(Icons.auto_awesome),
            const SizedBox(width: 8),
            Text('Preporučena zagonetka', style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold)),
          ]),
          const SizedBox(height: 8),
          Text(recommendation.headline, style: const TextStyle(fontStyle: FontStyle.italic)),
          const SizedBox(height: 12),
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            SizedBox(width: 130, child: ChessBoardView(fen: p.fen, size: 130, whiteBottom: p.fen.split(' ')[1] == 'w')),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(p.title, style: const TextStyle(fontWeight: FontWeight.bold)),
                Text('${p.themeName} · ELO ${p.rating}'),
                const SizedBox(height: 4),
                Text(p.goal, style: const TextStyle(fontSize: 12)),
                const SizedBox(height: 4),
                Text('Šansa za uspjeh: ${(recommendation.predictedSuccess * 100).round()}% · +${recommendation.expectedRatingGain} ELO', style: const TextStyle(fontSize: 12)),
                const SizedBox(height: 8),
                FilledButton(
                  onPressed: () async {
                    await Navigator.push(context, MaterialPageRoute(builder: (_) => PuzzleSolverScreen(puzzles: [p], mode: PuzzleMode.recommended, recommendationLogId: recommendation.recommendationLogId)));
                    onDone();
                  },
                  child: const Text('Riješi zagonetku'),
                ),
              ]),
            ),
          ]),
        ]),
      ),
    );
  }
}
