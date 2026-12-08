import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../account/premium_screen.dart';

Future<void> openRecommendedContent(BuildContext context, RecommendedContent content) async {
  if (content.isLocked) {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen()));
    return;
  }
  if (content.contentType == 'Video') {
    await openVideo(context, content.id);
  } else {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => CourseScreen(courseId: content.id)));
  }
}

Future<void> openVideo(BuildContext context, int id) async {
  try {
    final video = VideoGuide.fromJson(await context.read<ApiClient>().post('/api/video-guides/$id/open') as Json);
    if (video.videoUrl == null || !await launchUrl(Uri.parse(video.videoUrl!), mode: LaunchMode.externalApplication)) {
      if (context.mounted) showError(context, ApiException(0, tr('The video cannot be opened on this device.')));
    }
  } on ApiException catch (e) {
    if (!context.mounted) return;
    if (e.statusCode == 403) {
      await Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen()));
    } else {
      showError(context, e);
    }
  }
}

class VideoTile extends StatelessWidget {
  const VideoTile({super.key, required this.video});

  final VideoGuide video;

  @override
  Widget build(BuildContext context) => Card(
        child: ListTile(
          leading: AuthImage(fileId: video.thumbnailFileId, width: 88, height: 50),
          title: Text(video.title, maxLines: 2, overflow: TextOverflow.ellipsis),
          subtitle: Text('${video.authorName} · ${video.durationMinutes} min · ${video.categoryName}'),
          trailing: Icon(video.isLocked ? Icons.lock : Icons.play_circle_fill, color: video.isLocked ? Colors.amber.shade800 : Theme.of(context).colorScheme.primary),
          onTap: () => video.isLocked ? Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen())) : openVideo(context, video.id),
        ),
      );
}

class VideoGuidesScreen extends StatefulWidget {
  const VideoGuidesScreen({super.key});

  @override
  State<VideoGuidesScreen> createState() => _VideoGuidesScreenState();
}

class _VideoGuidesScreenState extends State<VideoGuidesScreen> {
  List<LookupItem> _categories = [];
  int? _categoryId;
  bool? _premium;
  late final PagedLoader<VideoGuide> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/video-guides', query: {'contentCategoryId': _categoryId, 'isPremium': _premium, 'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, VideoGuide.fromJson);
  });

  @override
  void initState() {
    super.initState();
    _loader.reload();
    context.read<ApiClient>().get('/api/content-categories/lookup').then((j) {
      if (mounted) setState(() => _categories = (j as List).map((e) => LookupItem.fromJson(e as Json)).toList());
    });
  }

  @override
  void dispose() {
    _loader.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Video guides'))),
        body: Column(children: [
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.all(8),
            child: Row(children: [
              ChoiceChip(label: Text(tr('All videos')), selected: _categoryId == null, onSelected: (_) {
                setState(() => _categoryId = null);
                _loader.reload();
              }),
              for (final c in _categories)
                Padding(
                  padding: const EdgeInsets.only(left: 8),
                  child: ChoiceChip(label: Text(c.name), selected: _categoryId == c.id, onSelected: (_) {
                    setState(() => _categoryId = c.id);
                    _loader.reload();
                  }),
                ),
              const SizedBox(width: 16),
              FilterChip(label: Text(tr('Free only')), selected: _premium == false, onSelected: (v) {
                setState(() => _premium = v ? false : null);
                _loader.reload();
              }),
            ]),
          ),
          Expanded(
            child: ListenableBuilder(
              listenable: _loader,
              builder: (context, _) {
                if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
                if (_loader.items.isEmpty) return EmptyView(message: tr('No video guides in this category.'));
                final featured = _loader.items.first;
                return ListView(padding: const EdgeInsets.all(12), children: [
                  Card(
                    clipBehavior: Clip.antiAlias,
                    child: InkWell(
                      onTap: () => featured.isLocked ? Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen())) : openVideo(context, featured.id),
                      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                        AuthImage(fileId: featured.thumbnailFileId, width: double.infinity, height: 180),
                        Padding(
                          padding: const EdgeInsets.all(12),
                          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                            Row(children: [
                              Chip(label: Text(tr('Featured'))),
                              const Spacer(),
                              if (featured.isPremium) Icon(featured.isLocked ? Icons.lock : Icons.workspace_premium, color: Colors.amber.shade800),
                            ]),
                            Text(featured.title, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold)),
                            Text('${featured.authorName} · ${featured.durationMinutes} min'),
                            if (featured.description != null) Text(featured.description!, maxLines: 2, overflow: TextOverflow.ellipsis),
                          ]),
                        ),
                      ]),
                    ),
                  ),
                  for (final v in _loader.items.skip(1)) VideoTile(video: v),
                  if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: Text(tr('Load more'))),
                ]);
              },
            ),
          ),
        ]),
      );
}

class CoursesScreen extends StatefulWidget {
  const CoursesScreen({super.key, this.categoryName, this.title});

  final String? categoryName;
  final String? title;

  @override
  State<CoursesScreen> createState() => _CoursesScreenState();
}

class _CoursesScreenState extends State<CoursesScreen> {
  List<Course>? _courses;
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final api = context.read<ApiClient>();
      int? categoryId;
      if (widget.categoryName != null) {
        final categories = (await api.get('/api/content-categories/lookup') as List).map((e) => LookupItem.fromJson(e as Json));
        categoryId = categories.where((c) => c.name == widget.categoryName).firstOrNull?.id;
      }
      final j = await api.get('/api/courses', query: {'contentCategoryId': categoryId, 'pageSize': 50});
      setState(() => _courses = PagedResult.fromJson(j as Json, Course.fromJson).items);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(widget.title ?? tr('Courses and lessons'))),
        body: _error != null
            ? ErrorView(message: _error!.message, onRetry: _load)
            : _courses == null
                ? const LoadingView()
                : _courses!.isEmpty
                    ? EmptyView(message: tr('No courses available.'))
                    : RefreshIndicator(
                        onRefresh: _load,
                        child: ListView(padding: const EdgeInsets.all(12), children: [
                          for (final c in _courses!)
                            Card(
                              child: ListTile(
                                leading: AuthImage(fileId: c.imageFileId, width: 80, height: 48),
                                title: Text(c.title),
                                subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                                  Text('${c.level.label} · ${tr('{n} lessons', {'n': c.lessonCount})} · ${c.authorName}'),
                                  const SizedBox(height: 4),
                                  LinearProgressIndicator(value: c.progress),
                                ]),
                                trailing: c.isLocked ? Icon(Icons.lock, color: Colors.amber.shade800) : const Icon(Icons.chevron_right),
                                onTap: () async {
                                  await Navigator.push(context, MaterialPageRoute(builder: (_) => CourseScreen(courseId: c.id)));
                                  await _load();
                                },
                              ),
                            ),
                        ]),
                      ),
      );
}

class CourseScreen extends StatefulWidget {
  const CourseScreen({super.key, required this.courseId});

  final int courseId;

  @override
  State<CourseScreen> createState() => _CourseScreenState();
}

class _CourseScreenState extends State<CourseScreen> {
  Course? _course;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await context.read<ApiClient>().get('/api/courses/${widget.courseId}');
      setState(() => _course = Course.fromJson(j as Json));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = _course;
    return Scaffold(
      appBar: AppBar(title: Text(c?.title ?? tr('Course'))),
      body: c == null
          ? const LoadingView()
          : ListView(padding: const EdgeInsets.all(16), children: [
              AuthImage(fileId: c.imageFileId, width: double.infinity, height: 160),
              const SizedBox(height: 12),
              Text(c.description ?? '', style: Theme.of(context).textTheme.bodyLarge),
              const SizedBox(height: 8),
              Text(tr('Progress: {done}/{total} lessons', {'done': c.completedLessons, 'total': c.lessonCount})),
              LinearProgressIndicator(value: c.progress),
              if (c.isLocked)
                Card(
                  color: Colors.amber.shade50,
                  child: ListTile(
                    leading: const Icon(Icons.lock),
                    title: Text(tr('Premium course')),
                    subtitle: Text(tr('The first lesson is free; the others require Coachess Premium.')),
                    onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen())),
                  ),
                ),
              SectionTitle(tr('Lessons')),
              for (final l in c.lessons)
                Card(
                  child: ListTile(
                    leading: CircleAvatar(backgroundColor: l.isCompleted ? Colors.green : null, child: l.isCompleted ? const Icon(Icons.check, color: Colors.white) : Text('${l.orderNo}')),
                    title: Text(l.title),
                    trailing: l.content == null ? const Icon(Icons.lock) : const Icon(Icons.chevron_right),
                    onTap: l.content == null
                        ? () => Navigator.push(context, MaterialPageRoute(builder: (_) => const PremiumScreen()))
                        : () async {
                            await Navigator.push(context, MaterialPageRoute(builder: (_) => LessonScreen(lesson: l)));
                            await _load();
                          },
                  ),
                ),
            ]),
    );
  }
}

class LessonScreen extends StatelessWidget {
  const LessonScreen({super.key, required this.lesson});

  final CourseLesson lesson;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Lesson {n}', {'n': lesson.orderNo}))),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          Text(lesson.title, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.bold)),
          const SizedBox(height: 12),
          if (lesson.fen != null && isValidFen(lesson.fen!)) ChessBoardView(fen: lesson.fen!),
          const SizedBox(height: 12),
          Text(lesson.content ?? '', style: Theme.of(context).textTheme.bodyLarge),
          const SizedBox(height: 24),
          FilledButton.icon(
            onPressed: lesson.isCompleted
                ? null
                : () async {
                    try {
                      await context.read<ApiClient>().post('/api/courses/lessons/${lesson.id}/complete');
                      if (!context.mounted) return;
                      showSuccess(context, tr('The lesson was marked as completed.'));
                      Navigator.pop(context);
                    } on ApiException catch (e) {
                      if (context.mounted) showError(context, e);
                    }
                  },
            icon: const Icon(Icons.check),
            label: Text(tr('Mark lesson as completed')),
          ),
          if (lesson.isCompleted) DisabledReason(reason: tr('The lesson is already completed.')),
        ]),
      );
}
