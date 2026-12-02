import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../widgets/desktop_widgets.dart';

class UsersScreen extends StatefulWidget {
  const UsersScreen({super.key});

  @override
  State<UsersScreen> createState() => _UsersScreenState();
}

class _UsersScreenState extends State<UsersScreen> {
  String _search = '';
  String? _role;
  bool? _active;
  int _page = 1;
  PagedResult<UserDto>? _result;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/users', query: {'search': _search, 'role': _role, 'isActive': _active, 'page': _page, 'pageSize': 15});
      setState(() => _result = PagedResult.fromJson(j as Json, UserDto.fromJson));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _edit(UserDto u) async {
    final saved = await showDialog<bool>(context: context, builder: (_) => _UserDialog(user: u));
    if (saved == true) await _load();
  }

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.all(16),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            Row(children: [
              SearchField(hint: 'Ime, korisničko ime ili e-mail', onChanged: (v) {
                _search = v;
                _page = 1;
                _load();
              }),
              const SizedBox(width: 12),
              DropdownFilter<String>(label: 'Uloga', value: _role, items: const {null: 'Sve uloge', 'Admin': 'Administrator', 'Coach': 'Trener', 'Player': 'Igrač'}, onChanged: (v) {
                _role = v;
                _page = 1;
                _load();
              }),
              const SizedBox(width: 12),
              DropdownFilter<bool>(label: 'Status računa', value: _active, items: const {null: 'Svi', true: 'Aktivni', false: 'Deaktivirani'}, onChanged: (v) {
                _active = v;
                _page = 1;
                _load();
              }),
            ]),
            const SizedBox(height: 8),
            Expanded(
              child: _result == null
                  ? const LoadingView()
                  : _result!.items.isEmpty
                      ? const EmptyView(message: 'Nema korisnika za zadane filtere.')
                      : SingleChildScrollView(
                          child: DataTable(columns: const [
                            DataColumn(label: Text('Korisnik')),
                            DataColumn(label: Text('E-mail')),
                            DataColumn(label: Text('Država')),
                            DataColumn(label: Text('ELO / Puzzle')),
                            DataColumn(label: Text('Uloge')),
                            DataColumn(label: Text('Premium')),
                            DataColumn(label: Text('Status')),
                            DataColumn(label: Text('Akcije')),
                          ], rows: [
                            for (final u in _result!.items)
                              DataRow(cells: [
                                DataCell(Row(children: [
                                  AuthImage(fileId: u.profileImageId, circle: true, size: 32, fallbackText: u.fullName),
                                  const SizedBox(width: 8),
                                  Text('${u.fullName}\n@${u.username}', style: const TextStyle(fontSize: 12)),
                                ])),
                                DataCell(Text(u.email)),
                                DataCell(Text(u.countryName ?? '—')),
                                DataCell(Text('${u.rating} / ${u.puzzleRating}')),
                                DataCell(Text(u.roles.map((r) => const {'Admin': 'Admin', 'Coach': 'Trener', 'Player': 'Igrač'}[r] ?? r).join(', '))),
                                DataCell(Icon(u.isPremium ? Icons.workspace_premium : Icons.remove, color: u.isPremium ? Colors.amber.shade800 : Colors.grey)),
                                DataCell(Text(u.isActive ? 'Aktivan' : 'Deaktiviran')),
                                DataCell(IconButton(tooltip: 'Uredi korisnika', onPressed: () => _edit(u), icon: const Icon(Icons.edit_outlined))),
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

class _UserDialog extends StatefulWidget {
  const _UserDialog({required this.user});

  final UserDto user;

  @override
  State<_UserDialog> createState() => _UserDialogState();
}

class _UserDialogState extends State<_UserDialog> {
  final _form = GlobalKey<FormState>();
  late final _first = TextEditingController(text: widget.user.firstName);
  late final _last = TextEditingController(text: widget.user.lastName);
  late final _email = TextEditingController(text: widget.user.email);
  late final _phone = TextEditingController(text: widget.user.phoneNumber);
  late final _bio = TextEditingController(text: widget.user.bio);
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  late int? _countryId = widget.user.countryId;
  late bool _active = widget.user.isActive;
  late final Set<String> _roles = widget.user.roles.toSet();
  bool _changePassword = false;
  List<LookupItem> _countries = [];
  ApiException? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    context.read<ApiClient>().get('/api/countries/lookup').then((j) {
      if (mounted) setState(() => _countries = (j as List).map((e) => LookupItem.fromJson(e as Json)).toList());
    });
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    if (_roles.isEmpty) {
      setState(() => _error = ApiException(400, 'Korisnik mora imati barem jednu ulogu.'));
      return;
    }
    setState(() => _busy = true);
    try {
      await context.read<ApiClient>().put('/api/users/${widget.user.id}', {
        'firstName': _first.text.trim(),
        'lastName': _last.text.trim(),
        'email': _email.text.trim(),
        'phoneNumber': _phone.text.trim().isEmpty ? null : _phone.text.trim(),
        'countryId': _countryId,
        'bio': _bio.text.trim().isEmpty ? null : _bio.text.trim(),
        'isActive': _active,
        'roles': _roles.toList(),
        'newPassword': _changePassword ? _password.text : null,
        'confirmPassword': _changePassword ? _confirm.text : null,
      });
      if (mounted) {
        showSuccess(context, 'Podaci korisnika ${_first.text.trim()} ${_last.text.trim()} su sačuvani.');
        Navigator.pop(context, true);
      }
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Dialog(
        child: SizedBox(
          width: 560,
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Form(
              key: _form,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                DialogHeader('Uređivanje korisnika @${widget.user.username}'),
                Row(children: [
                  Expanded(child: TextFormField(controller: _first, decoration: const InputDecoration(labelText: 'Ime *'), validator: (v) => Validators.length(v, 2, 50, 'Ime'))),
                  const SizedBox(width: 12),
                  Expanded(child: TextFormField(controller: _last, decoration: const InputDecoration(labelText: 'Prezime *'), validator: (v) => Validators.length(v, 2, 50, 'Prezime'))),
                ]),
                const SizedBox(height: 12),
                TextFormField(controller: _email, decoration: InputDecoration(labelText: 'E-mail *', errorText: _error?.field('Email')), validator: Validators.email),
                const SizedBox(height: 12),
                TextFormField(controller: _phone, decoration: const InputDecoration(labelText: 'Telefon', helperText: 'Format: +387 61 234 567'), validator: Validators.phone),
                const SizedBox(height: 12),
                DropdownButtonFormField<int>(
                  initialValue: _countryId,
                  decoration: const InputDecoration(labelText: 'Država *'),
                  items: [for (final c in _countries) DropdownMenuItem(value: c.id, child: Text(c.name))],
                  onChanged: (v) => setState(() => _countryId = v),
                  validator: (v) => v == null ? 'Odaberite državu.' : null,
                ),
                const SizedBox(height: 12),
                TextFormField(controller: _bio, maxLines: 2, decoration: const InputDecoration(labelText: 'Biografija'), validator: (v) => Validators.optionalMax(v, 1000, 'Biografija')),
                const SizedBox(height: 8),
                const Text('Uloge', style: TextStyle(fontWeight: FontWeight.w600)),
                Wrap(spacing: 8, children: [
                  for (final r in const {'Admin': 'Administrator', 'Coach': 'Trener', 'Player': 'Igrač'}.entries)
                    FilterChip(label: Text(r.value), selected: _roles.contains(r.key), onSelected: (v) => setState(() => v ? _roles.add(r.key) : _roles.remove(r.key))),
                ]),
                SwitchListTile(contentPadding: EdgeInsets.zero, title: const Text('Račun aktivan'), value: _active, onChanged: (v) => setState(() => _active = v)),
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Postavi novu lozinku'),
                  subtitle: const Text('Administrator ne mora znati staru lozinku.'),
                  value: _changePassword,
                  onChanged: (v) => setState(() => _changePassword = v!),
                ),
                if (_changePassword) ...[
                  TextFormField(controller: _password, obscureText: true, decoration: const InputDecoration(labelText: 'Nova lozinka *'), validator: (v) => _changePassword ? Validators.password(v) : null),
                  const SizedBox(height: 12),
                  TextFormField(
                    controller: _confirm,
                    obscureText: true,
                    decoration: const InputDecoration(labelText: 'Potvrda nove lozinke *'),
                    validator: (v) => _changePassword && v != _password.text ? 'Lozinke se ne podudaraju.' : null,
                  ),
                ],
                if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.fullMessage, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                const SizedBox(height: 16),
                FilledButton(onPressed: _busy ? null : _save, child: const Text('Sačuvaj')),
              ]),
            ),
          ),
        ),
      );
}
