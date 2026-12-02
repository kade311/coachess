import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

class ForgotPasswordScreen extends StatefulWidget {
  const ForgotPasswordScreen({super.key});

  @override
  State<ForgotPasswordScreen> createState() => _ForgotPasswordScreenState();
}

class _ForgotPasswordScreenState extends State<ForgotPasswordScreen> {
  final _emailForm = GlobalKey<FormState>();
  final _resetForm = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _code = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _codeSent = false;
  bool _busy = false;
  ApiException? _error;

  Future<void> _sendCode() async {
    if (!_emailForm.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<ApiClient>().post('/api/auth/forgot-password', {'email': _email.text.trim()});
      setState(() => _codeSent = true);
      if (mounted) showSuccess(context, 'Ako račun postoji, kod za reset je poslan na ${_email.text.trim()}.');
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _reset() async {
    if (!_resetForm.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<ApiClient>().post('/api/auth/reset-password', {'email': _email.text.trim(), 'code': _code.text.trim(), 'newPassword': _password.text, 'confirmPassword': _confirm.text});
      if (!mounted) return;
      showSuccess(context, 'Lozinka je promijenjena. Prijavite se novom lozinkom.');
      Navigator.pop(context);
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Reset lozinke')),
        body: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Form(
              key: _emailForm,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                const Text('Unesite e-mail adresu računa. Poslaćemo vam 6-cifreni kod koji vrijedi 30 minuta.'),
                const SizedBox(height: 16),
                TextFormField(controller: _email, enabled: !_codeSent, keyboardType: TextInputType.emailAddress, decoration: InputDecoration(labelText: 'E-mail *', errorText: _error?.field('Email')), validator: Validators.email),
                const SizedBox(height: 12),
                if (!_codeSent) FilledButton(onPressed: _busy ? null : _sendCode, child: const Text('Pošalji kod')),
              ]),
            ),
            if (_codeSent)
              Form(
                key: _resetForm,
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  TextFormField(
                    controller: _code,
                    keyboardType: TextInputType.number,
                    decoration: InputDecoration(labelText: 'Kod iz e-maila *', helperText: '6 cifara', errorText: _error?.field('Code')),
                    validator: (v) => RegExp(r'^\d{6}$').hasMatch(v?.trim() ?? '') ? null : 'Kod mora imati tačno 6 cifara.',
                  ),
                  const SizedBox(height: 12),
                  TextFormField(controller: _password, obscureText: true, decoration: const InputDecoration(labelText: 'Nova lozinka *'), validator: Validators.password),
                  const SizedBox(height: 12),
                  TextFormField(controller: _confirm, obscureText: true, decoration: const InputDecoration(labelText: 'Potvrda nove lozinke *'), validator: (v) => v != _password.text ? 'Lozinke se ne podudaraju.' : null),
                  const SizedBox(height: 16),
                  FilledButton(onPressed: _busy ? null : _reset, child: const Text('Postavi novu lozinku')),
                  TextButton(onPressed: _busy ? null : () => setState(() => _codeSent = false), child: const Text('Pošalji novi kod')),
                ]),
              ),
            if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
          ]),
        ),
      );
}
