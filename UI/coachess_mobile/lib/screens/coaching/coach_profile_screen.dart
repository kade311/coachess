import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../learn/content_screens.dart';
import 'booking_screen.dart';
import 'group_sessions_screen.dart';

class CoachProfileScreen extends StatefulWidget {
  const CoachProfileScreen({super.key, required this.coachId});

  final int coachId;

  @override
  State<CoachProfileScreen> createState() => _CoachProfileScreenState();
}

class _CoachProfileScreenState extends State<CoachProfileScreen> {
  CoachDetails? _coach;
  List<GroupSession> _sessions = [];
  List<VideoGuide> _videos = [];
  ReviewSummary? _reviews;
  ApiException? _error;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([
        _api.get('/api/coaches/${widget.coachId}'),
        _api.get('/api/group-sessions', query: {'coachProfileId': widget.coachId, 'pageSize': 5}),
        _api.get('/api/video-guides', query: {'coachProfileId': widget.coachId, 'pageSize': 5}),
        _api.get('/api/coaches/${widget.coachId}/reviews', query: {'pageSize': 10}),
      ]);
      setState(() {
        _coach = CoachDetails.fromJson(r[0] as Json);
        _sessions = PagedResult.fromJson(r[1] as Json, GroupSession.fromJson).items;
        _videos = PagedResult.fromJson(r[2] as Json, VideoGuide.fromJson).items;
        _reviews = ReviewSummary.fromJson(r[3] as Json);
        _error = null;
      });
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _writeReview() async {
    final saved = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => _ReviewForm(coachId: widget.coachId));
    if (saved == true) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final c = _coach;
    return Scaffold(
      appBar: AppBar(title: Text(c?.fullName ?? tr('Coach profile'))),
      body: _error != null
          ? ErrorView(message: _error!.message, onRetry: _load)
          : c == null
              ? const LoadingView()
              : RefreshIndicator(
                  onRefresh: _load,
                  child: ListView(padding: const EdgeInsets.all(16), children: [
                    Row(children: [
                      AuthImage(fileId: c.profileImageId, circle: true, size: 84, fallbackText: c.fullName),
                      const SizedBox(width: 16),
                      Expanded(
                        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                          Text(c.fullName, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.bold)),
                          Text(c.fideTitleName ?? tr('Coach')),
                          Text('${c.specializationName} · ${c.countryName ?? ''}'),
                        ]),
                      ),
                    ]),
                    const SizedBox(height: 16),
                    Row(children: [
                      _Stat(value: c.averageRating.toStringAsFixed(1), label: tr('Rating|stars')),
                      _Stat(value: '${c.studentCount}', label: tr('Students')),
                      _Stat(value: '${c.completedSessions}', label: tr('Sessions|count')),
                      _Stat(value: '${c.yearsExperience}', label: tr('Years exp.')),
                    ]),
                    SectionTitle(tr('About the coach')),
                    Text(c.biography),
                    if (c.methodology != null) ...[SectionTitle(tr('Methodology')), Text(c.methodology!)],
                    if (c.competitiveExperience != null) ...[SectionTitle(tr('Competitive experience')), Text(c.competitiveExperience!)],
                    SectionTitle(tr('Services')),
                    Card(
                      child: ListTile(
                        leading: const Icon(Icons.person),
                        title: Text(tr('Private lesson')),
                        subtitle: Text(tr('{price} / 60 min · video call or PGN analysis', {'price': Fmt.money(c.sessionPriceCents)})),
                        trailing: FilledButton(
                          onPressed: c.userId == context.read<AuthState>().user!.id ? null : () => Navigator.push(context, MaterialPageRoute(builder: (_) => BookingScreen(coach: c))),
                          child: Text(tr('Book')),
                        ),
                      ),
                    ),
                    if (_sessions.isNotEmpty) ...[
                      SectionTitle(tr('Group sessions')),
                      for (final s in _sessions) GroupSessionCard(session: s, onChanged: _load),
                    ],
                    if (_videos.isNotEmpty) ...[
                      SectionTitle(tr('Video guides')),
                      for (final v in _videos) VideoTile(video: v),
                    ],
                    SectionTitle(tr('Reviews ({n})', {'n': _reviews?.totalCount ?? 0}), trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                      const Icon(Icons.star, color: Colors.amber, size: 18),
                      Text(' ${_reviews?.averageRating.toStringAsFixed(1) ?? '-'}'),
                    ])),
                    if (_reviews != null) ...[
                      Card(
                        color: _reviews!.canReview.allowed ? null : Theme.of(context).colorScheme.surfaceContainerHighest,
                        child: ListTile(
                          leading: Icon(_reviews!.canReview.allowed ? Icons.rate_review_outlined : Icons.lock_outline),
                          title: Text(tr('Leave a review')),
                          subtitle: Text(_reviews!.canReview.allowed ? tr('Share your experience from the lesson.') : _reviews!.canReview.reason ?? ''),
                          trailing: FilledButton.tonal(onPressed: _reviews!.canReview.allowed ? _writeReview : null, child: Text(tr('Write'))),
                        ),
                      ),
                      if (_reviews!.reviews.items.isEmpty) EmptyView(message: tr('The coach has no reviews yet.')),
                      for (final r in _reviews!.reviews.items)
                        ListTile(
                          leading: AuthImage(fileId: r.authorImageId, circle: true, size: 40, fallbackText: r.authorName),
                          title: Row(children: [
                            Expanded(child: Text(r.authorName)),
                            for (var i = 0; i < 5; i++) Icon(i < r.rating ? Icons.star : Icons.star_border, size: 14, color: Colors.amber),
                          ]),
                          subtitle: Text('${r.comment}\n${Fmt.date(r.createdAt)}'),
                          isThreeLine: true,
                        ),
                    ],
                  ]),
                ),
    );
  }
}

class _Stat extends StatelessWidget {
  const _Stat({required this.value, required this.label});

  final String value;
  final String label;

  @override
  Widget build(BuildContext context) => Expanded(
        child: Card(
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 10),
            child: Column(children: [
              Text(value, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.bold)),
              Text(label, style: const TextStyle(fontSize: 11)),
            ]),
          ),
        ),
      );
}

class _ReviewForm extends StatefulWidget {
  const _ReviewForm({required this.coachId});

  final int coachId;

  @override
  State<_ReviewForm> createState() => _ReviewFormState();
}

class _ReviewFormState extends State<_ReviewForm> {
  final _form = GlobalKey<FormState>();
  final _comment = TextEditingController();
  int _rating = 5;
  ApiException? _error;

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/coaches/${widget.coachId}/reviews', {'rating': _rating, 'comment': _comment.text.trim()});
      if (!mounted) return;
      showSuccess(context, tr('Thank you! Your review was published.'));
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(20, 20, 20, MediaQuery.of(context).viewInsets.bottom + 20),
        child: Form(
          key: _form,
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Text(tr('Coach review'), style: Theme.of(context).textTheme.titleLarge),
              const Spacer(),
              IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close)),
            ]),
            Row(mainAxisAlignment: MainAxisAlignment.center, children: [
              for (var i = 1; i <= 5; i++) IconButton(onPressed: () => setState(() => _rating = i), icon: Icon(i <= _rating ? Icons.star : Icons.star_border, color: Colors.amber, size: 32)),
            ]),
            TextFormField(
              controller: _comment,
              maxLines: 4,
              maxLength: 1000,
              decoration: InputDecoration(labelText: tr('Comment *'), errorText: _error?.field('Comment')),
              validator: (v) => Validators.length(v, 10, 1000, tr('Comment')),
            ),
            if (_error != null && _error!.fieldErrors.isEmpty) Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
            const SizedBox(height: 8),
            FilledButton(onPressed: _submit, child: Text(tr('Publish review'))),
          ]),
        ),
      );
}
