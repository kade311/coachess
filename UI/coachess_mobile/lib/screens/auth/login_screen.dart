import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'forgot_password_screen.dart';
import 'register_screen.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _form = GlobalKey<FormState>();
  final _username = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  bool _obscure = true;
  String? _error;

  Future<void> _login() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<AuthState>().login(_username.text.trim(), _password.text);
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = context.watch<AuthState>().sessionMessage;
    return Scaffold(
      appBar: AppBar(actions: const [LanguageSwitcher(), SizedBox(width: 8)]),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Form(
              key: _form,
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Icon(Icons.extension, size: 64, color: Theme.of(context).colorScheme.primary),
                const SizedBox(height: 8),
                Text('Coachess', textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineMedium?.copyWith(fontWeight: FontWeight.bold)),
                Text(tr('Learn, play and improve with the best coaches.'), textAlign: TextAlign.center),
                const SizedBox(height: 32),
                if (session != null) Padding(padding: const EdgeInsets.only(bottom: 12), child: Text(session, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                TextFormField(
                  controller: _username,
                  decoration: InputDecoration(labelText: tr('Username'), prefixIcon: Icon(Icons.person_outline)),
                  validator: (v) => Validators.required(v, tr('Enter your username.')),
                ),
                const SizedBox(height: 16),
                TextFormField(
                  controller: _password,
                  obscureText: _obscure,
                  decoration: InputDecoration(
                    labelText: tr('Password'),
                    prefixIcon: const Icon(Icons.lock_outline),
                    suffixIcon: IconButton(icon: Icon(_obscure ? Icons.visibility : Icons.visibility_off), onPressed: () => setState(() => _obscure = !_obscure)),
                  ),
                  validator: (v) => Validators.required(v, tr('Enter your password.')),
                  onFieldSubmitted: (_) => _login(),
                ),
                if (_error != null) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error))),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton(onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const ForgotPasswordScreen())), child: Text(tr('Forgot password?'))),
                ),
                FilledButton(
                  onPressed: _busy ? null : _login,
                  child: Padding(padding: const EdgeInsets.all(14), child: _busy ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)) : Text(tr('Sign in'))),
                ),
                const SizedBox(height: 12),
                OutlinedButton(
                  onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const RegisterScreen())),
                  child: Padding(padding: EdgeInsets.all(14), child: Text(tr('Create account'))),
                ),
              ]),
            ),
          ),
        ),
      ),
    );
  }
}
