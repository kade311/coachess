import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'content_screens.dart';
import 'games_history_screen.dart';
import 'puzzle_solver_screen.dart';
import 'puzzles_screen.dart';

class LearnScreen extends StatefulWidget {
  const LearnScreen({super.key});

  @override
  State<LearnScreen> createState() => _LearnScreenState();
}

class _LearnScreenState extends State<LearnScreen> {
  Puzzle? _daily;
  RecommendedPuzzle? _recommendation;
  List<WeaknessItem> _weaknesses = [];
  List<Course> _courses = [];
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final api = context.read<ApiClient>();
    try {
      final r = await Future.wait([
        api.get('/api/puzzles/daily'),
        api.get('/api/recommendations/puzzles', query: {'count': 1}),
        api.get('/api/recommendations/weaknesses'),
        api.get('/api/courses', query: {'pageSize': 6}),
      ]);
      setState(() {
        _daily = Puzzle.fromJson(r[0] as Json);
        final recs = (r[1] as List).map((e) => RecommendedPuzzle.fromJson(e as Json)).toList();
        _recommendation = recs.isEmpty ? null : recs.first;
        _weaknesses = ((r[2] as Json)['items'] as List).map((e) => WeaknessItem.fromJson(e as Json)).take(4).toList();
        _courses = PagedResult.fromJson(r[3] as Json, Course.fromJson).items.where((c) => c.completedLessons > 0 && c.completedLessons < c.lessonCount).toList();
        _error = null;
      });
      if (mounted) await context.read<AuthState>().refreshUser();
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  void _open(Widget screen) => Navigator.push(context, MaterialPageRoute(builder: (_) => screen)).then((_) => _load());

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    return Scaffold(
      appBar: AppBar(title: Text(tr('Learn & Practice'))),
      body: RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          if (_error != null) ErrorView(message: _error!.message, onRetry: _load),
          Row(children: [
            Expanded(child: Card(child: ListTile(leading: const Icon(Icons.sports_esports), title: Text('${user.rating}'), subtitle: Text(tr('Game ELO'))))),
            Expanded(child: Card(child: ListTile(leading: const Icon(Icons.extension), title: Text('${user.puzzleRating}'), subtitle: Text(tr('Puzzle rating'))))),
          ]),
          if (_daily != null)
            Card(
              child: ListTile(
                leading: SizedBox(width: 56, child: ChessBoardView(fen: _daily!.fen, size: 56)),
                title: Text(tr('Puzzle of the day')),
                subtitle: Text('${_daily!.themeName} · ELO ${_daily!.rating}'),
                trailing: const Icon(Icons.play_arrow),
                onTap: () => _open(PuzzleSolverScreen(puzzles: [_daily!], mode: PuzzleMode.daily)),
              ),
            ),
          if (_recommendation != null)
            Card(
              color: Theme.of(context).colorScheme.secondaryContainer,
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Row(children: [
                    const Icon(Icons.auto_awesome),
                    const SizedBox(width: 8),
                    Text(tr('Recommended: {theme}', {'theme': _recommendation!.puzzle.themeName}), style: const TextStyle(fontWeight: FontWeight.bold)),
                  ]),
                  const SizedBox(height: 6),
                  Text(_recommendation!.headline),
                  const SizedBox(height: 6),
                  Wrap(spacing: 8, children: [
                    Chip(label: Text(tr('Difficulty: {r}', {'r': _recommendation!.puzzle.rating}))),
                    Chip(label: Text(tr('Expected gain: +{g} ELO', {'g': _recommendation!.expectedRatingGain}))),
                  ]),
                  Align(
                    alignment: Alignment.centerRight,
                    child: FilledButton(
                      onPressed: () => _open(PuzzleSolverScreen(puzzles: [_recommendation!.puzzle], mode: PuzzleMode.recommended, recommendationLogId: _recommendation!.recommendationLogId)),
                      child: Text(tr('Solve')),
                    ),
                  ),
                ]),
              ),
            ),
          SectionTitle(tr('Modules')),
          GridView.count(
            crossAxisCount: 2,
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            childAspectRatio: 1.7,
            children: [
              _Module(icon: Icons.extension, title: tr('Puzzles'), onTap: () => _open(const PuzzlesScreen())),
              _Module(icon: Icons.flag, title: tr('Endgame drills'), onTap: () => _open(CoursesScreen(categoryName: 'Endgames', title: tr('Endgame drills')))),
              _Module(icon: Icons.menu_book, title: tr('Interactive lessons'), onTap: () => _open(CoursesScreen(title: tr('Courses and lessons')))),
              _Module(icon: Icons.analytics, title: tr('Game analysis'), onTap: () => _open(const GamesHistoryScreen())),
              _Module(icon: Icons.ondemand_video, title: tr('Video guides'), onTap: () => _open(const VideoGuidesScreen())),
            ],
          ),
          if (_weaknesses.isNotEmpty) ...[
            SectionTitle(tr('Your weaknesses (ML model estimate)')),
            for (final w in _weaknesses)
              Card(
                child: ListTile(
                  leading: CircularProgressIndicator(value: w.severity, color: Colors.redAccent, backgroundColor: Colors.green.shade100),
                  title: Text(w.area),
                  subtitle: Text(w.explanation),
                ),
              ),
          ],
          if (_courses.isNotEmpty) ...[
            SectionTitle(tr('Keep practising')),
            for (final c in _courses)
              Card(
                child: ListTile(
                  title: Text(c.title),
                  subtitle: LinearProgressIndicator(value: c.progress),
                  trailing: Text('${c.completedLessons}/${c.lessonCount}'),
                  onTap: () => _open(CourseScreen(courseId: c.id)),
                ),
              ),
          ],
        ]),
      ),
    );
  }
}

class _Module extends StatelessWidget {
  const _Module({required this.icon, required this.title, required this.onTap});

  final IconData icon;
  final String title;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
        child: InkWell(
          onTap: onTap,
          child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
            Icon(icon, size: 30, color: Theme.of(context).colorScheme.primary),
            const SizedBox(height: 6),
            Text(title, textAlign: TextAlign.center, style: const TextStyle(fontWeight: FontWeight.w600)),
          ]),
        ),
      );
}
