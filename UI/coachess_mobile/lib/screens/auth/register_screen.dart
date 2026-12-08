import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class RegisterScreen extends StatefulWidget {
  const RegisterScreen({super.key});

  @override
  State<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends State<RegisterScreen> {
  final _form = GlobalKey<FormState>();
  final _first = TextEditingController();
  final _last = TextEditingController();
  final _username = TextEditingController();
  final _email = TextEditingController();
  final _phone = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  List<LookupItem> _countries = [];
  int? _countryId;
  bool _busy = false;
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    _loadCountries();
  }

  Future<void> _loadCountries() async {
    try {
      final j = await context.read<ApiClient>().get('/api/auth/register/countries');
      setState(() => _countries = (j as List).map((e) => LookupItem.fromJson(e as Json)).toList());
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  Future<void> _register() async {
    setState(() => _error = null);
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await context.read<AuthState>().register({
        'firstName': _first.text.trim(),
        'lastName': _last.text.trim(),
        'username': _username.text.trim(),
        'email': _email.text.trim(),
        'phoneNumber': _phone.text.trim().isEmpty ? null : _phone.text.trim(),
        'countryId': _countryId,
        'password': _password.text,
        'confirmPassword': _confirm.text,
      });
      if (mounted) Navigator.popUntil(context, (r) => r.isFirst);
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Sign up'))),
        body: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Form(
            key: _form,
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              TextFormField(controller: _first, decoration: InputDecoration(labelText: tr('First name *'), errorText: _error?.field('FirstName')), validator: (v) => Validators.length(v, 2, 50, tr('First name'))),
              const SizedBox(height: 12),
              TextFormField(controller: _last, decoration: InputDecoration(labelText: tr('Last name *'), errorText: _error?.field('LastName')), validator: (v) => Validators.length(v, 2, 50, tr('Last name'))),
              const SizedBox(height: 12),
              TextFormField(controller: _username, decoration: InputDecoration(labelText: tr('Username *'), errorText: _error?.field('Username')), validator: Validators.username),
              const SizedBox(height: 12),
              TextFormField(controller: _email, keyboardType: TextInputType.emailAddress, decoration: InputDecoration(labelText: tr('Email *'), errorText: _error?.field('Email')), validator: Validators.email),
              const SizedBox(height: 12),
              TextFormField(controller: _phone, keyboardType: TextInputType.phone, decoration: InputDecoration(labelText: tr('Phone'), helperText: tr('Format: +387 61 234 567'), errorText: _error?.field('PhoneNumber')), validator: Validators.phone),
              const SizedBox(height: 12),
              DropdownButtonFormField<int>(
                isExpanded: true,
                initialValue: _countryId,
                decoration: InputDecoration(labelText: tr('Country *'), errorText: _error?.field('CountryId')),
                items: [for (final c in _countries) DropdownMenuItem(value: c.id, child: Text(c.name))],
                onChanged: (v) => setState(() => _countryId = v),
                validator: (v) => v == null ? tr('Select a country from the list.') : null,
              ),
              const SizedBox(height: 12),
              TextFormField(controller: _password, obscureText: true, decoration: InputDecoration(labelText: tr('Password *'), helperText: tr('At least 8 characters, a letter and a digit'), errorText: _error?.field('Password')), validator: Validators.password),
              const SizedBox(height: 12),
              TextFormField(controller: _confirm, obscureText: true, decoration: InputDecoration(labelText: tr('Confirm password *')), validator: (v) => v != _password.text ? tr('The passwords do not match.') : null),
              if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
              const SizedBox(height: 20),
              FilledButton(onPressed: _busy ? null : _register, child: Padding(padding: EdgeInsets.all(14), child: Text(tr('Create account')))),
            ]),
          ),
        ),
      );
}
