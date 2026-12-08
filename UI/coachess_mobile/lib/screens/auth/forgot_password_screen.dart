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
      if (mounted) showSuccess(context, tr('If the account exists, a reset code was sent to {email}.', {'email': _email.text.trim()}));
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
      showSuccess(context, tr('Your password was changed. Sign in with the new password.'));
      Navigator.pop(context);
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Reset password'))),
        body: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Form(
              key: _emailForm,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text(tr('Enter the account email. We will send you a 6-digit code that is valid for 30 minutes.')),
                const SizedBox(height: 16),
                TextFormField(controller: _email, enabled: !_codeSent, keyboardType: TextInputType.emailAddress, decoration: InputDecoration(labelText: tr('Email *'), errorText: _error?.field('Email')), validator: Validators.email),
                const SizedBox(height: 12),
                if (!_codeSent) FilledButton(onPressed: _busy ? null : _sendCode, child: Text(tr('Send code'))),
              ]),
            ),
            if (_codeSent)
              Form(
                key: _resetForm,
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  TextFormField(
                    controller: _code,
                    keyboardType: TextInputType.number,
                    decoration: InputDecoration(labelText: tr('Code from the email *'), helperText: tr('6 digits'), errorText: _error?.field('Code')),
                    validator: (v) => RegExp(r'^\d{6}$').hasMatch(v?.trim() ?? '') ? null : tr('The code must have exactly 6 digits.'),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(controller: _password, obscureText: true, decoration: InputDecoration(labelText: tr('New password *')), validator: Validators.password),
                  const SizedBox(height: 12),
                  TextFormField(controller: _confirm, obscureText: true, decoration: InputDecoration(labelText: tr('Confirm new password *')), validator: (v) => v != _password.text ? tr('The passwords do not match.') : null),
                  const SizedBox(height: 16),
                  FilledButton(onPressed: _busy ? null : _reset, child: Text(tr('Set a new password'))),
                  TextButton(onPressed: _busy ? null : () => setState(() => _codeSent = false), child: Text(tr('Send a new code'))),
                ]),
              ),
            if (_error != null && _error!.fieldErrors.isEmpty) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error))),
          ]),
        ),
      );
}
