import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:image_picker/image_picker.dart';
import 'package:provider/provider.dart';

import '../learn/puzzle_solver_screen.dart';

class ClubsScreen extends StatefulWidget {
  const ClubsScreen({super.key});

  @override
  State<ClubsScreen> createState() => _ClubsScreenState();
}

class _ClubsScreenState extends State<ClubsScreen> {
  bool _mine = false;
  String _search = '';
  Timer? _debounce;
  late final PagedLoader<Club> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/clubs', query: {'mineOnly': _mine, 'search': _search, 'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, Club.fromJson);
  });

  @override
  void initState() {
    super.initState();
    _loader.reload();
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _loader.dispose();
    super.dispose();
  }

  Future<void> _joinByCode() async {
    final controller = TextEditingController();
    final form = GlobalKey<FormState>();
    final code = await showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(tr('Join with an invite')),
        content: Form(
          key: form,
          child: TextFormField(
            controller: controller,
            textCapitalization: TextCapitalization.characters,
            decoration: InputDecoration(labelText: tr('Invite code'), helperText: tr('8 capital letters or digits')),
            validator: (v) => RegExp(r'^[A-Z0-9]{8}$').hasMatch(v?.trim().toUpperCase() ?? '') ? null : tr('The code must have 8 capital letters or digits.'),
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('Cancel'))),
          FilledButton(onPressed: () => form.currentState!.validate() ? Navigator.pop(ctx, controller.text.trim().toUpperCase()) : null, child: Text(tr('Join'))),
        ],
      ),
    );
    if (code == null || !mounted) return;
    try {
      final club = Club.fromJson(await context.read<ApiClient>().post('/api/clubs/join-by-code', {'inviteCode': code}) as Json);
      if (!mounted) return;
      showSuccess(context, tr('You joined the club {name}.', {'name': club.name}));
      await Navigator.push(context, MaterialPageRoute(builder: (_) => ClubScreen(clubId: club.id)));
      await _loader.reload();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _create() async {
    final created = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => const _CreateClubScreen()));
    if (created == true) await _loader.reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Clubs')), actions: [
          IconButton(tooltip: tr('Join with a code'), onPressed: _joinByCode, icon: const Icon(Icons.vpn_key_outlined)),
          IconButton(tooltip: tr('Create club'), onPressed: _create, icon: const Icon(Icons.add)),
        ]),
        body: Column(children: [
          Padding(
            padding: const EdgeInsets.all(12),
            child: Row(children: [
              Expanded(
                child: TextField(
                  decoration: InputDecoration(prefixIcon: Icon(Icons.search), hintText: tr('Search clubs'), isDense: true),
                  onChanged: (v) {
                    _debounce?.cancel();
                    _debounce = Timer(const Duration(milliseconds: 400), () {
                      _search = v.trim();
                      _loader.reload();
                    });
                  },
                ),
              ),
              const SizedBox(width: 8),
              FilterChip(label: Text(tr('Mine')), selected: _mine, onSelected: (v) {
                setState(() => _mine = v);
                _loader.reload();
              }),
            ]),
          ),
          Expanded(
            child: ListenableBuilder(
              listenable: _loader,
              builder: (context, _) {
                if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
                if (_loader.items.isEmpty) return EmptyView(message: tr('No clubs.'));
                return ListView(children: [
                  for (final c in _loader.items)
                    Card(
                      child: ListTile(
                        leading: AuthImage(fileId: c.logoFileId, size: 52, fallbackText: c.name),
                        title: Text(c.name),
                        subtitle: Text('${tr('{n} members · {online} online', {'n': c.memberCount, 'online': c.onlineMembers})} · ${c.countryName ?? ''}'),
                        trailing: c.isMember ? Chip(label: Text(tr('Member'))) : const Icon(Icons.chevron_right),
                        onTap: () async {
                          await Navigator.push(context, MaterialPageRoute(builder: (_) => ClubScreen(clubId: c.id)));
                          await _loader.reload();
                        },
                      ),
                    ),
                  if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: Text(tr('Load more'))),
                ]);
              },
            ),
          ),
        ]),
      );
}

class _CreateClubScreen extends StatefulWidget {
  const _CreateClubScreen();

  @override
  State<_CreateClubScreen> createState() => _CreateClubScreenState();
}

class _CreateClubScreenState extends State<_CreateClubScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _description = TextEditingController();
  List<LookupItem> _countries = [];
  int? _countryId;
  int? _logoId;
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    context.read<ApiClient>().get('/api/countries/lookup').then((j) {
      if (mounted) setState(() => _countries = (j as List).map((e) => LookupItem.fromJson(e as Json)).toList());
    });
  }

  Future<void> _pickLogo() async {
    final id = await uploadPickedImage(context, 'ClubLogo');
    if (id != null) setState(() => _logoId = id);
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/clubs', {'name': _name.text.trim(), 'description': _description.text.trim(), 'countryId': _countryId, 'logoFileId': _logoId});
      if (!mounted) return;
      showSuccess(context, tr('The club "{name}" was created. You are its admin.', {'name': _name.text.trim()}));
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('New club'))),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            Center(child: GestureDetector(onTap: _pickLogo, child: AuthImage(fileId: _logoId, size: 96))),
            TextButton(onPressed: _pickLogo, child: Text(tr('Choose a logo'))),
            TextFormField(controller: _name, decoration: InputDecoration(labelText: tr('Club name *'), errorText: _error?.field('Name')), validator: (v) => Validators.length(v, 3, 100, tr('Name'))),
            const SizedBox(height: 12),
            TextFormField(controller: _description, maxLines: 4, decoration: InputDecoration(labelText: tr('Community description')), validator: (v) => Validators.optionalMax(v, 2000, tr('Description'))),
            const SizedBox(height: 12),
            DropdownButtonFormField<int>(
              isExpanded: true,
              initialValue: _countryId,
              decoration: InputDecoration(labelText: tr('Country *')),
              items: [for (final c in _countries) DropdownMenuItem(value: c.id, child: Text(c.name))],
              onChanged: (v) => setState(() => _countryId = v),
              validator: (v) => v == null ? tr('Select a country.') : null,
            ),
            if (_error != null && _error!.fieldErrors.isEmpty) Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
            const SizedBox(height: 16),
            FilledButton(onPressed: _save, child: Text(tr('Create club'))),
          ]),
        ),
      );
}

Future<int?> uploadPickedImage(BuildContext context, String category) async {
  final file = await ImagePicker().pickImage(source: ImageSource.gallery, maxWidth: 1280, imageQuality: 85);
  if (file == null || !context.mounted) return null;
  final name = file.name.toLowerCase();
  try {
    final j = await context.read<ApiClient>().upload('/api/files', await file.readAsBytes(), file.name, name.endsWith('.png') ? 'image/png' : 'image/jpeg', {'category': category});
    return UploadedFile.fromJson(j as Json).id;
  } on ApiException catch (e) {
    if (context.mounted) showError(context, e);
    return null;
  }
}

class ClubScreen extends StatefulWidget {
  const ClubScreen({super.key, required this.clubId});

  final int clubId;

  @override
  State<ClubScreen> createState() => _ClubScreenState();
}

class _ClubScreenState extends State<ClubScreen> {
  Club? _club;
  List<ClubPost> _posts = [];
  List<ClubEvent> _events = [];
  List<ClubMember> _members = [];
  List<Puzzle> _puzzles = [];

  ApiClient get _api => context.read<ApiClient>();
  bool get _isAdmin => _club?.myRole == ClubRole.admin;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([
        _api.get('/api/clubs/${widget.clubId}'),
        _api.get('/api/clubs/${widget.clubId}/posts', query: {'pageSize': 20}),
        _api.get('/api/clubs/${widget.clubId}/events', query: {'pageSize': 20}),
        _api.get('/api/clubs/${widget.clubId}/leaderboard', query: {'pageSize': 50}),
      ]);
      final club = Club.fromJson(r[0] as Json);
      List<Puzzle> puzzles = [];
      if (club.isMember) {
        puzzles = PagedResult.fromJson(await _api.get('/api/puzzles', query: {'clubId': widget.clubId, 'pageSize': 20}) as Json, Puzzle.fromJson).items;
      }
      if (!mounted) return;
      setState(() {
        _club = club;
        _posts = PagedResult.fromJson(r[1] as Json, ClubPost.fromJson).items;
        _events = PagedResult.fromJson(r[2] as Json, ClubEvent.fromJson).items;
        _members = PagedResult.fromJson(r[3] as Json, ClubMember.fromJson).items;
        _puzzles = puzzles;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _act(Future<dynamic> Function() action, String message) async {
    try {
      await action();
      if (mounted) showSuccess(context, message);
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _newPost() async {
    final saved = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => _PostForm(clubId: widget.clubId));
    if (saved == true) await _load();
  }

  Future<void> _newEvent() async {
    final saved = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => _EventForm(clubId: widget.clubId));
    if (saved == true) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final c = _club;
    if (c == null) return Scaffold(appBar: AppBar(), body: const LoadingView());
    return DefaultTabController(
      length: 4,
      child: Scaffold(
        appBar: AppBar(
          title: Text(c.name),
          bottom: TabBar(isScrollable: true, tabs: [Tab(text: tr('Feed')), Tab(text: tr('Events')), Tab(text: tr('Leaderboard')), Tab(text: tr('Puzzles'))]),
        ),
        floatingActionButton: _isAdmin
            ? FloatingActionButton.extended(
                onPressed: () => showModalBottomSheet(
                  context: context,
                  builder: (ctx) => Column(mainAxisSize: MainAxisSize.min, children: [
                    ListTile(leading: const Icon(Icons.post_add), title: Text(tr('New post')), onTap: () {
                      Navigator.pop(ctx);
                      _newPost();
                    }),
                    ListTile(leading: const Icon(Icons.event), title: Text(tr('New event')), onTap: () {
                      Navigator.pop(ctx);
                      _newEvent();
                    }),
                  ]),
                ),
                icon: const Icon(Icons.add),
                label: Text(tr('Post|verb')),
              )
            : null,
        body: Column(children: [
          Padding(
            padding: const EdgeInsets.all(12),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              AuthImage(fileId: c.logoFileId, size: 64, fallbackText: c.name),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(tr('{n} members · {online} online', {'n': c.memberCount, 'online': c.onlineMembers})),
                  if (c.description != null) Text(c.description!, maxLines: 3, overflow: TextOverflow.ellipsis, style: const TextStyle(fontSize: 12)),
                  const SizedBox(height: 6),
                  Wrap(spacing: 8, runSpacing: 4, crossAxisAlignment: WrapCrossAlignment.center, children: [
                    if (c.isMember) Chip(label: Text(c.myRole?.label ?? tr('Member'))),
                    if (c.isMember && c.inviteCode != null)
                      TextButton.icon(
                        onPressed: () async {
                          await Clipboard.setData(ClipboardData(text: tr('Join the club {name} on Coachess, invite code: {code}', {'name': c.name, 'code': c.inviteCode})));
                          if (context.mounted) showSuccess(context, tr('The invite was copied (code {code}).', {'code': c.inviteCode}));
                        },
                        icon: const Icon(Icons.share, size: 18),
                        label: Text(tr('Invite')),
                      ),
                    if (!c.isMember)
                      FilledButton(onPressed: () => _act(() => _api.post('/api/clubs/${c.id}/join', {}), tr('You joined the club.')), child: Text(tr('Join')))
                    else if (c.myRole != ClubRole.admin)
                      OutlinedButton(
                        onPressed: () async {
                          if (await confirmAction(context, title: tr('Leave club'), message: tr('Leave the club {name}?', {'name': c.name}), confirmLabel: tr('Leave'), destructive: true)) {
                            await _act(() => _api.post('/api/clubs/${c.id}/leave'), tr('You left the club.'));
                          }
                        },
                        child: Text(tr('Leave')),
                      ),
                  ]),
                ]),
              ),
            ]),
          ),
          Expanded(
            child: TabBarView(children: [
              _posts.isEmpty
                  ? EmptyView(message: tr('The club has no posts yet.'))
                  : ListView(children: [
                      for (final p in _posts)
                        Card(
                          clipBehavior: Clip.antiAlias,
                          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                            if (p.imageFileId != null) AuthImage(fileId: p.imageFileId, width: double.infinity, height: 160),
                            ListTile(title: Text(p.title, style: const TextStyle(fontWeight: FontWeight.bold)), subtitle: Text('${p.authorName} · ${Fmt.dateTime(p.createdAt)}')),
                            Padding(padding: const EdgeInsets.symmetric(horizontal: 16), child: Text(p.content)),
                            Align(
                              alignment: Alignment.centerRight,
                              child: TextButton.icon(
                                onPressed: () => showModalBottomSheet(context: context, isScrollControlled: true, builder: (_) => _CommentsSheet(post: p, canComment: c.isMember)).then((_) => _load()),
                                icon: const Icon(Icons.comment_outlined),
                                label: Text(tr('Comments ({n})', {'n': p.commentCount})),
                              ),
                            ),
                          ]),
                        ),
                    ]),
              _events.isEmpty
                  ? EmptyView(message: tr('No upcoming events.'))
                  : ListView(children: [
                      for (final e in _events)
                        Card(
                          child: ListTile(
                            leading: const Icon(Icons.event),
                            title: Text(e.title),
                            subtitle: Text('${Fmt.dateTime(e.startsAt)} · ${e.location ?? ''}\n${tr('{n} registered', {'n': '${e.registeredCount}${e.capacity != null ? '/${e.capacity}' : ''}'})}'),
                            isThreeLine: true,
                            trailing: !c.isMember
                                ? Tooltip(message: tr('Only members can register'), child: Icon(Icons.lock_outline))
                                : e.isRegistered
                                    ? TextButton(onPressed: () => _act(() => _api.post('/api/clubs/events/${e.id}/unregister'), tr('You unregistered from the event.')), child: Text(tr('Unregister')))
                                    : FilledButton.tonal(
                                        onPressed: e.capacity != null && e.registeredCount >= e.capacity! ? null : () => _act(() => _api.post('/api/clubs/events/${e.id}/register'), tr('You registered for "{title}".', {'title': e.title})),
                                        child: Text(tr('Register')),
                                      ),
                          ),
                        ),
                    ]),
              ListView(children: [
                for (final m in _members)
                  Container(
                    color: m.isMe ? Theme.of(context).colorScheme.primaryContainer : null,
                    child: ListTile(
                      leading: CircleAvatar(child: Text('${m.position}')),
                      title: Text('${m.fideTitleCode != null ? '${m.fideTitleCode} ' : ''}${m.user.fullName}${m.isMe ? ' (${tr('you')})' : ''}'),
                      subtitle: Text(m.role.label),
                      trailing: Text('${m.user.rating}', style: const TextStyle(fontWeight: FontWeight.bold)),
                    ),
                  ),
              ]),
              !c.isMember
                  ? EmptyView(message: tr('Club puzzles are available to members only.'), icon: Icons.lock_outline)
                  : _puzzles.isEmpty
                      ? EmptyView(message: tr('The club has no puzzles.'))
                      : ListView(children: [
                          for (final p in _puzzles)
                            ListTile(
                              leading: SizedBox(width: 48, child: ChessBoardView(fen: p.fen, size: 48)),
                              title: Text(p.title),
                              subtitle: Text('${p.themeName} · ELO ${p.rating}'),
                              onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => PuzzleSolverScreen(puzzles: [p], mode: PuzzleMode.club))),
                            ),
                        ]),
            ]),
          ),
        ]),
      ),
    );
  }
}

class _CommentsSheet extends StatefulWidget {
  const _CommentsSheet({required this.post, required this.canComment});

  final ClubPost post;
  final bool canComment;

  @override
  State<_CommentsSheet> createState() => _CommentsSheetState();
}

class _CommentsSheetState extends State<_CommentsSheet> {
  final _controller = TextEditingController();
  List<Comment> _comments = [];
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final j = await context.read<ApiClient>().get('/api/clubs/posts/${widget.post.id}/comments', query: {'pageSize': 50});
    if (mounted) setState(() => _comments = PagedResult.fromJson(j as Json, Comment.fromJson).items);
  }

  Future<void> _send() async {
    if (_controller.text.trim().isEmpty) {
      setState(() => _error = tr('The comment cannot be empty.'));
      return;
    }
    try {
      await context.read<ApiClient>().post('/api/clubs/posts/${widget.post.id}/comments', {'content': _controller.text.trim()});
      _controller.clear();
      setState(() => _error = null);
      await _load();
    } on ApiException catch (e) {
      setState(() => _error = e.fullMessage);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.of(context).viewInsets.bottom),
        child: SizedBox(
          height: 460,
          child: Column(children: [
            ListTile(title: Text(widget.post.title), trailing: IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close))),
            Expanded(
              child: _comments.isEmpty
                  ? EmptyView(message: tr('No comments yet.'))
                  : ListView(children: [
                      for (final c in _comments)
                        ListTile(
                          leading: AuthImage(fileId: c.authorImageId, circle: true, size: 36, fallbackText: c.authorName),
                          title: Text(c.authorName),
                          subtitle: Text('${c.content}\n${Fmt.dateTime(c.createdAt)}'),
                        ),
                    ]),
            ),
            if (widget.canComment)
              Padding(
                padding: const EdgeInsets.all(8),
                child: Row(children: [
                  Expanded(child: TextField(controller: _controller, maxLength: 1000, decoration: InputDecoration(hintText: tr('Write a comment...'), errorText: _error, counterText: ''))),
                  IconButton(onPressed: _send, icon: const Icon(Icons.send)),
                ]),
              )
            else
              Padding(padding: EdgeInsets.all(12), child: DisabledReason(reason: tr('Only club members can comment.'))),
          ]),
        ),
      );
}

class _PostForm extends StatefulWidget {
  const _PostForm({required this.clubId});

  final int clubId;

  @override
  State<_PostForm> createState() => _PostFormState();
}

class _PostFormState extends State<_PostForm> {
  final _form = GlobalKey<FormState>();
  final _title = TextEditingController();
  final _content = TextEditingController();
  int? _imageId;

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/clubs/${widget.clubId}/posts', {'title': _title.text.trim(), 'content': _content.text.trim(), 'imageFileId': _imageId});
      if (!mounted) return;
      showSuccess(context, tr('The post was published and the members notified.'));
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(context).viewInsets.bottom + 16),
        child: Form(
          key: _form,
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [Expanded(child: Text(tr('New post'), style: Theme.of(context).textTheme.titleLarge)), IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close))]),
            TextFormField(controller: _title, decoration: InputDecoration(labelText: tr('Title *')), validator: (v) => Validators.length(v, 3, 150, tr('Title'))),
            const SizedBox(height: 12),
            TextFormField(controller: _content, maxLines: 4, decoration: InputDecoration(labelText: tr('Text *')), validator: (v) => Validators.length(v, 5, 4000, tr('Text'))),
            const SizedBox(height: 12),
            Row(children: [
              AuthImage(fileId: _imageId, width: 96, height: 54),
              const SizedBox(width: 12),
              OutlinedButton.icon(
                onPressed: () async {
                  final id = await uploadPickedImage(context, 'PostImage');
                  if (id != null) setState(() => _imageId = id);
                },
                icon: const Icon(Icons.image),
                label: Text(tr('Image')),
              ),
            ]),
            const SizedBox(height: 12),
            FilledButton(onPressed: _save, child: Text(tr('Post|verb'))),
          ]),
        ),
      );
}

class _EventForm extends StatefulWidget {
  const _EventForm({required this.clubId});

  final int clubId;

  @override
  State<_EventForm> createState() => _EventFormState();
}

class _EventFormState extends State<_EventForm> {
  final _form = GlobalKey<FormState>();
  final _title = TextEditingController();
  final _description = TextEditingController();
  final _location = TextEditingController();
  final _capacity = TextEditingController();
  DateTime _startsAt = DateTime.now().add(const Duration(days: 7)).copyWith(hour: 19, minute: 0);

  Future<void> _pickDate() async {
    final date = await showDatePicker(context: context, initialDate: _startsAt, firstDate: DateTime.now(), lastDate: DateTime.now().add(const Duration(days: 365)));
    if (date == null || !mounted) return;
    final time = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(_startsAt));
    if (time == null) return;
    setState(() => _startsAt = DateTime(date.year, date.month, date.day, time.hour, time.minute));
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/clubs/${widget.clubId}/events', {
        'title': _title.text.trim(),
        'description': _description.text.trim(),
        'startsAt': _startsAt.toUtc().toIso8601String(),
        'location': _location.text.trim(),
        'capacity': _capacity.text.trim().isEmpty ? null : int.parse(_capacity.text.trim()),
      });
      if (!mounted) return;
      showSuccess(context, tr('The event was created.'));
      Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(16, 16, 16, MediaQuery.of(context).viewInsets.bottom + 16),
        child: Form(
          key: _form,
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [Expanded(child: Text(tr('New event'), style: Theme.of(context).textTheme.titleLarge)), IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close))]),
            TextFormField(controller: _title, decoration: InputDecoration(labelText: tr('Name *')), validator: (v) => Validators.length(v, 3, 150, tr('Name'))),
            const SizedBox(height: 12),
            TextFormField(controller: _description, maxLines: 2, decoration: InputDecoration(labelText: tr('Description')), validator: (v) => Validators.optionalMax(v, 2000, tr('Description'))),
            ListTile(contentPadding: EdgeInsets.zero, leading: const Icon(Icons.event), title: Text(Fmt.dateTime(_startsAt)), trailing: TextButton(onPressed: _pickDate, child: Text(tr('Change')))),
            TextFormField(controller: _location, decoration: InputDecoration(labelText: tr('Location')), validator: (v) => Validators.optionalMax(v, 200, tr('Location'))),
            const SizedBox(height: 12),
            TextFormField(
              controller: _capacity,
              keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: tr('Capacity (optional)')),
              validator: (v) => (v?.trim().isEmpty ?? true) ? null : Validators.intRange(v, 2, 1000, tr('Capacity')),
            ),
            const SizedBox(height: 12),
            FilledButton(onPressed: _save, child: Text(tr('Create event'))),
          ]),
        ),
      );
}
