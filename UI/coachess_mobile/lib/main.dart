import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:provider/provider.dart';

import 'screens/auth/login_screen.dart';
import 'screens/home_shell.dart';

const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://10.0.2.2:5000');

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await initializeDateFormatting('bs');
  await initializeDateFormatting('en');
  await I18n.instance.load();
  final api = ApiClient(apiBaseUrl);
  runApp(MultiProvider(
    providers: [
      Provider<ApiClient>.value(value: api),
      ChangeNotifierProvider(create: (_) => AuthState(api)),
      ChangeNotifierProvider(create: (_) => NotificationPoller(api)),
    ],
    child: const CoachessApp(),
  ));
}

class CoachessApp extends StatefulWidget {
  const CoachessApp({super.key});

  @override
  State<CoachessApp> createState() => _CoachessAppState();
}

class _CoachessAppState extends State<CoachessApp> {
  final _navigatorKey = GlobalKey<NavigatorState>();
  late final AuthState _auth = context.read<AuthState>();

  @override
  void initState() {
    super.initState();
    _auth.addListener(_onAuthChanged);
  }

  @override
  void dispose() {
    _auth.removeListener(_onAuthChanged);
    super.dispose();
  }

  void _onAuthChanged() {
    if (!_auth.isLoggedIn) {
      context.read<NotificationPoller>().stop();
      _navigatorKey.currentState?.popUntil((route) => route.isFirst);
    }
  }

  @override
  Widget build(BuildContext context) {
    // Rebuilding the whole app with a new key applies a language change to every open screen.
    return ListenableBuilder(listenable: I18n.instance, builder: (context, _) => _app(I18n.instance.language));
  }

  Widget _app(AppLanguage language) {
    return MaterialApp(
      key: ValueKey(language),
      navigatorKey: _navigatorKey,
      title: 'Coachess',
      debugShowCheckedModeBanner: false,
      locale: Locale(language.name),
      supportedLocales: const [Locale('en'), Locale('bs')],
      localizationsDelegates: const [GlobalMaterialLocalizations.delegate, GlobalWidgetsLocalizations.delegate, GlobalCupertinoLocalizations.delegate],
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF2E5E4E)),
        useMaterial3: true,
        inputDecorationTheme: const InputDecorationTheme(border: OutlineInputBorder()),
      ),
      home: Consumer<AuthState>(builder: (context, auth, _) => auth.isLoggedIn ? const HomeShell() : const LoginScreen()),
    );
  }
}
