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
              Text('Filteri', style: Theme.of(ctx).textTheme.titleLarge),
              const Spacer(),
              IconButton(onPressed: () => Navigator.pop(ctx), icon: const Icon(Icons.close)),
            ]),
            DropdownButtonFormField<int?>(
              initialValue: _specializationId,
              decoration: const InputDecoration(labelText: 'Specijalizacija'),
              items: [const DropdownMenuItem<int?>(value: null, child: Text('Sve')), for (final s in _specializations) DropdownMenuItem<int?>(value: s.id, child: Text(s.name))],
              onChanged: (v) => setLocal(() => _specializationId = v),
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<int?>(
              initialValue: _titleId,
              decoration: const InputDecoration(labelText: 'FIDE titula'),
              items: [const DropdownMenuItem<int?>(value: null, child: Text('Sve')), for (final t in _titles) DropdownMenuItem<int?>(value: t.id, child: Text(t.name))],
              onChanged: (v) => setLocal(() => _titleId = v),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: () {
                Navigator.pop(ctx);
                _loader.reload();
              },
              child: const Text('Primijeni'),
            ),
          ]),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Treneri'), actions: [
          IconButton(
            tooltip: 'Grupne sesije',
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
                  decoration: const InputDecoration(prefixIcon: Icon(Icons.search), hintText: 'Pretraga po imenu ili oblasti', isDense: true),
                  onChanged: (v) {
                    _debounce?.cancel();
                    _debounce = Timer(const Duration(milliseconds: 400), () {
                      _search = v.trim();
                      _loader.reload();
                    });
                  },
                ),
              ),
              IconButton(tooltip: 'Filteri', onPressed: _filters, icon: const Icon(Icons.tune)),
              PopupMenuButton<String>(
                tooltip: 'Sortiranje',
                icon: const Icon(Icons.sort),
                initialValue: _sort,
                onSelected: (v) {
                  _sort = v;
                  _loader.reload();
                },
                itemBuilder: (_) => const [
                  PopupMenuItem(value: 'rating', child: Text('Najbolje ocijenjeni')),
                  PopupMenuItem(value: 'reviews', child: Text('Najviše recenzija')),
                  PopupMenuItem(value: 'fide', child: Text('FIDE rejting')),
                  PopupMenuItem(value: 'price', child: Text('Najniža cijena')),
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
                if (_loader.items.isEmpty) return const EmptyView(message: 'Nema trenera za zadane kriterije.');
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
                                Text('${c.fideTitleCode ?? ''} ${c.fullName}'.trim(), style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16)),
                                Text('${c.specializationName} · FIDE ${c.fideRating}'),
                                Row(children: [
                                  const Icon(Icons.star, size: 16, color: Colors.amber),
                                  Text(' ${c.averageRating.toStringAsFixed(1)} (${c.reviewCount}) · ${c.studentCount} učenika'),
                                ]),
                                Text('${Fmt.money(c.sessionPriceCents)} / sesija', style: TextStyle(color: Theme.of(context).colorScheme.primary)),
                              ]),
                            ),
                            FilledButton.tonal(
                              onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => CoachProfileScreen(coachId: c.id))),
                              child: const Text('View Profile'),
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
