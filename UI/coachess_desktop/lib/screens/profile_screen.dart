import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class ProfileScreen extends StatefulWidget {
  const ProfileScreen({super.key});

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  final _profileForm = GlobalKey<FormState>();
  final _passwordForm = GlobalKey<FormState>();
  late final UserDto _user = context.read<AuthState>().user!;
  late final _first = TextEditingController(text: _user.firstName);
  late final _last = TextEditingController(text: _user.lastName);
  late final _email = TextEditingController(text: _user.email);
  late final _phone = TextEditingController(text: _user.phoneNumber);
  late int? _countryId = _user.countryId;
  final _current = TextEditingController();
  final _new = TextEditingController();
  final _confirm = TextEditingController();
  List<LookupItem> _countries = [];
  ApiException? _profileError;
  ApiException? _passwordError;

  @override
  void initState() {
    super.initState();
    context.read<ApiClient>().get('/api/countries/lookup').then((j) {
      if (mounted) setState(() => _countries = (j as List).map((e) => LookupItem.fromJson(e as Json)).toList());
    });
  }

  Future<void> _saveProfile() async {
    if (!_profileForm.currentState!.validate()) return;
    try {
      final j = await context.read<ApiClient>().put('/api/users/me', {
        'firstName': _first.text.trim(),
        'lastName': _last.text.trim(),
        'email': _email.text.trim(),
        'phoneNumber': _phone.text.trim().isEmpty ? null : _phone.text.trim(),
        'countryId': _countryId,
      });
      if (!mounted) return;
      context.read<AuthState>().updateUser(UserDto.fromJson(j as Json));
      setState(() => _profileError = null);
      showSuccess(context, 'Profil je ažuriran.');
    } on ApiException catch (e) {
      setState(() => _profileError = e);
    }
  }

  Future<void> _changePassword() async {
    if (!_passwordForm.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/auth/change-password', {'currentPassword': _current.text, 'newPassword': _new.text, 'confirmPassword': _confirm.text});
      _current.clear();
      _new.clear();
      _confirm.clear();
      setState(() => _passwordError = null);
      if (mounted) showSuccess(context, 'Lozinka je uspješno promijenjena.');
    } on ApiException catch (e) {
      setState(() => _passwordError = e);
    }
  }

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
        padding: const EdgeInsets.all(16),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(
            child: Card(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Form(
                  key: _profileForm,
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    Text('Lični podaci', style: Theme.of(context).textTheme.titleMedium),
                    const SizedBox(height: 16),
                    TextFormField(controller: _first, decoration: const InputDecoration(labelText: 'Ime *'), validator: (v) => Validators.length(v, 2, 50, 'Ime')),
                    const SizedBox(height: 12),
                    TextFormField(controller: _last, decoration: const InputDecoration(labelText: 'Prezime *'), validator: (v) => Validators.length(v, 2, 50, 'Prezime')),
                    const SizedBox(height: 12),
                    TextFormField(controller: _email, decoration: InputDecoration(labelText: 'E-mail *', errorText: _profileError?.field('Email')), validator: Validators.email),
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
                    const SizedBox(height: 16),
                    FilledButton(onPressed: _saveProfile, child: const Text('Sačuvaj profil')),
                  ]),
                ),
              ),
            ),
          ),
          const SizedBox(width: 16),
          Expanded(
            child: Card(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Form(
                  key: _passwordForm,
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    Text('Promjena lozinke', style: Theme.of(context).textTheme.titleMedium),
                    const SizedBox(height: 16),
                    TextFormField(controller: _current, obscureText: true, decoration: InputDecoration(labelText: 'Trenutna lozinka *', errorText: _passwordError?.field('CurrentPassword')), validator: (v) => Validators.required(v, 'Unesite trenutnu lozinku.')),
                    const SizedBox(height: 12),
                    TextFormField(controller: _new, obscureText: true, decoration: const InputDecoration(labelText: 'Nova lozinka *'), validator: Validators.password),
                    const SizedBox(height: 12),
                    TextFormField(controller: _confirm, obscureText: true, decoration: const InputDecoration(labelText: 'Potvrda nove lozinke *'), validator: (v) => v != _new.text ? 'Lozinke se ne podudaraju.' : null),
                    const SizedBox(height: 16),
                    FilledButton(onPressed: _changePassword, child: const Text('Promijeni lozinku')),
                  ]),
                ),
              ),
            ),
          ),
        ]),
      );
}
