import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:provider/provider.dart';

import 'screens/login_screen.dart';
import 'screens/shell.dart';

const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://localhost:5000');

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
    child: const CoachessAdminApp(),
  ));
}

class CoachessAdminApp extends StatefulWidget {
  const CoachessAdminApp({super.key});

  @override
  State<CoachessAdminApp> createState() => _CoachessAdminAppState();
}

class _CoachessAdminAppState extends State<CoachessAdminApp> {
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
      title: 'Coachess Admin',
      debugShowCheckedModeBanner: false,
      locale: Locale(language.name),
      supportedLocales: const [Locale('en'), Locale('bs')],
      localizationsDelegates: const [GlobalMaterialLocalizations.delegate, GlobalWidgetsLocalizations.delegate, GlobalCupertinoLocalizations.delegate],
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF2E5E4E)),
        useMaterial3: true,
        inputDecorationTheme: const InputDecorationTheme(border: OutlineInputBorder(), isDense: true),
      ),
      home: Consumer<AuthState>(
        builder: (context, auth, _) => auth.isLoggedIn ? const AdminShell() : const LoginScreen(),
      ),
    );
  }
}
