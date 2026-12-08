import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'coach_profile_screen.dart';
import 'group_sessions_screen.dart';

class CoachesScreen extends StatefulWidget {
  const CoachesScreen({super.key});

  @override
  State<CoachesScreen> createState() => _CoachesScreenState();
}

class _CoachesScreenState extends State<CoachesScreen> {
  late final PagedLoader<CoachListItem> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/coaches', query: {'search': _search, 'sortBy': _sort, 'specializationId': _specializationId, 'fideTitleId': _titleId, 'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, CoachListItem.fromJson);
  });
  final _scroll = ScrollController();
  String _search = '';
  String _sort = 'rating';
  int? _specializationId;
  int? _titleId;
  List<LookupItem> _specializations = [];
  List<LookupItem> _titles = [];
  Timer? _debounce;

  @override
  void initState() {
    super.initState();
    _loader.reload();
    _scroll.addListener(() {
      if (_scroll.position.pixels > _scroll.position.maxScrollExtent - 200) _loader.loadMore();
    });
    final api = context.read<ApiClient>();
    Future.wait([api.get('/api/specializations/lookup'), api.get('/api/fide-titles/lookup')]).then((r) {
      if (!mounted) return;
      setState(() {
        _specializations = (r[0] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
        _titles = (r[1] as List).map((e) => LookupItem.fromJson(e as Json)).toList();
      });
    }).catchError((Object e) {
      if (mounted) showError(context, e);
    });
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _scroll.dispose();
    _loader.dispose();
    super.dispose();
  }

  void _filters() {
    showModalBottomSheet(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setLocal) => Padding(
          padding: const EdgeInsets.all(20),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Text(tr('Filters'), style: Theme.of(ctx).textTheme.titleLarge),
              const Spacer(),
              IconButton(onPressed: () => Navigator.pop(ctx), icon: const Icon(Icons.close)),
            ]),
            DropdownButtonFormField<int?>(
              isExpanded: true,
              initialValue: _specializationId,
              decoration: InputDecoration(labelText: tr('Specialization')),
              items: [DropdownMenuItem<int?>(value: null, child: Text(tr('All'))), for (final s in _specializations) DropdownMenuItem<int?>(value: s.id, child: Text(s.name))],
              onChanged: (v) => setLocal(() => _specializationId = v),
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<int?>(
              isExpanded: true,
              initialValue: _titleId,
              decoration: InputDecoration(labelText: tr('FIDE title')),
              items: [DropdownMenuItem<int?>(value: null, child: Text(tr('All'))), for (final t in _titles) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
              onChanged: (v) => setLocal(() => _titleId = v),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: () {
                Navigator.pop(ctx);
                _loader.reload();
              },
              child: Text(tr('Apply')),
            ),
          ]),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Coaches')), actions: [
          IconButton(
            tooltip: tr('Group sessions'),
            onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const GroupSessionsScreen())),
            icon: const Icon(Icons.groups_2_outlined),
          ),
        ]),
        body: Column(children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
            child: Row(children: [
              Expanded(
                child: TextField(
                  decoration: InputDecoration(prefixIcon: Icon(Icons.search), hintText: tr('Search by name or area'), isDense: true),
                  onChanged: (v) {
                    _debounce?.cancel();
                    _debounce = Timer(const Duration(milliseconds: 400), () {
                      _search = v.trim();
                      _loader.reload();
                    });
                  },
                ),
              ),
              IconButton(tooltip: tr('Filters'), onPressed: _filters, icon: const Icon(Icons.tune)),
              PopupMenuButton<String>(
                tooltip: tr('Sort'),
                icon: const Icon(Icons.sort),
                initialValue: _sort,
                onSelected: (v) {
                  _sort = v;
                  _loader.reload();
                },
                itemBuilder: (_) => [
                  PopupMenuItem(value: 'rating', child: Text(tr('Top rated'))),
                  PopupMenuItem(value: 'reviews', child: Text(tr('Most reviews'))),
                  PopupMenuItem(value: 'fide', child: Text(tr('FIDE rating'))),
                  PopupMenuItem(value: 'price', child: Text(tr('Lowest price'))),
                ],
              ),
            ]),
          ),
          Expanded(
            child: ListenableBuilder(
              listenable: _loader,
              builder: (context, _) {
                if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
                if (_loader.error != null && _loader.items.isEmpty) return ErrorView(message: _loader.error!.message, onRetry: _loader.reload);
                if (_loader.items.isEmpty) return EmptyView(message: tr('No coaches match the criteria.'));
                return RefreshIndicator(
                  onRefresh: _loader.reload,
                  child: ListView.builder(
                    controller: _scroll,
                    padding: const EdgeInsets.all(12),
                    itemCount: _loader.items.length + (_loader.hasMore ? 1 : 0),
                    itemBuilder: (context, i) {
                      if (i >= _loader.items.length) return const LoadingView();
                      final c = _loader.items[i];
                      return Card(
                        child: Padding(
                          padding: const EdgeInsets.all(12),
                          child: Row(children: [
                            AuthImage(fileId: c.profileImageId, circle: true, size: 60, fallbackText: c.fullName),
                            const SizedBox(width: 12),
                            Expanded(
                              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                                Text('${c.fideTitleCode ?? ''} ${c.fullName}'.trim(), maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16)),
                                Text('${c.specializationName} · FIDE ${c.fideRating}', maxLines: 1, overflow: TextOverflow.ellipsis),
                                Row(children: [
                                  const Icon(Icons.star, size: 16, color: Colors.amber),
                                  Flexible(
                                    child: Text(
                                      ' ${c.averageRating.toStringAsFixed(1)} (${c.reviewCount}) · ${tr('{n} students', {'n': c.studentCount})}',
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                    ),
                                  ),
                                ]),
                                Text(tr('{price} / session', {'price': Fmt.money(c.sessionPriceCents)}), style: TextStyle(color: Theme.of(context).colorScheme.primary)),
                              ]),
                            ),
                            const SizedBox(width: 8),
                            FilledButton.tonal(
                              style: FilledButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 12)),
                              onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => CoachProfileScreen(coachId: c.id))),
                              child: Text(tr('View profile')),
                            ),
                          ]),
                        ),
                      );
                    },
                  ),
                );
              },
            ),
          ),
        ]),
      );
}
