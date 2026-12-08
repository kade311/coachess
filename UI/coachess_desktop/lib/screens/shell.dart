import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'bookings_screen.dart';
import 'coach_verification_screen.dart';
import 'content_screen.dart';
import 'dashboard_screen.dart';
import 'notifications_screen.dart';
import 'profile_screen.dart';
import 'recommender_screen.dart';
import 'reference_screen.dart';
import 'tournaments_screen.dart';
import 'transactions_screen.dart';
import 'users_screen.dart';

class AdminShell extends StatefulWidget {
  const AdminShell({super.key});

  @override
  State<AdminShell> createState() => _AdminShellState();
}

class _AdminShellState extends State<AdminShell> {
  int _index = 0;

  static List<(IconData, String)> get _items => [
    (Icons.dashboard_outlined, tr('Dashboard')),
    (Icons.verified_user_outlined, tr('Coach verification')),
    (Icons.emoji_events_outlined, tr('Tournaments')),
    (Icons.extension_outlined, tr('Content and puzzles')),
    (Icons.receipt_long_outlined, tr('Stripe transactions')),
    (Icons.event_note_outlined, tr('Bookings')),
    (Icons.people_outline, tr('Users')),
    (Icons.psychology_outlined, tr('Recommender system')),
    (Icons.tune, tr('Reference data')),
    (Icons.notifications_outlined, tr('Notifications')),
    (Icons.manage_accounts_outlined, tr('My profile')),
  ];

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => context.read<NotificationPoller>().start());
  }

  Widget _page() => switch (_index) {
        0 => DashboardScreen(onOpenVerification: () => setState(() => _index = 1), onOpenTransactions: () => setState(() => _index = 4)),
        1 => const CoachVerificationScreen(),
        2 => const TournamentsScreen(),
        3 => const ContentScreen(),
        4 => const TransactionsScreen(),
        5 => const BookingsScreen(),
        6 => const UsersScreen(),
        7 => const RecommenderScreen(),
        8 => const ReferenceScreen(),
        9 => const NotificationsScreen(),
        _ => const ProfileScreen(),
      };

  Future<void> _logout() async {
    if (!await confirmAction(context, title: tr('Sign out'), message: tr('Do you want to sign out of the admin panel?'), confirmLabel: tr('Sign out'))) return;
    if (!mounted) return;
    context.read<NotificationPoller>().stop();
    await context.read<AuthState>().logout();
  }

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    final unread = context.watch<NotificationPoller>().unread;
    return Scaffold(
      body: Row(children: [
        Container(
          width: 250,
          color: Theme.of(context).colorScheme.primary,
          child: Column(children: [
            const SizedBox(height: 24),
            const Row(mainAxisAlignment: MainAxisAlignment.center, children: [
              Icon(Icons.extension, color: Colors.white, size: 30),
              SizedBox(width: 8),
              Text('Coachess', style: TextStyle(color: Colors.white, fontSize: 22, fontWeight: FontWeight.bold)),
            ]),
            const SizedBox(height: 24),
            Expanded(
              child: ListView.builder(
                itemCount: _items.length,
                itemBuilder: (context, i) => ListTile(
                  selected: i == _index,
                  selectedTileColor: Colors.white24,
                  leading: Icon(_items[i].$1, color: Colors.white),
                  title: Text(_items[i].$2, style: const TextStyle(color: Colors.white), maxLines: 1, overflow: TextOverflow.ellipsis),
                  trailing: i == 9 && unread > 0 ? Badge(label: Text('$unread')) : null,
                  onTap: () => setState(() => _index = i),
                ),
              ),
            ),
          ]),
        ),
        Expanded(
          child: Column(children: [
            Container(
              height: 64,
              padding: const EdgeInsets.symmetric(horizontal: 24),
              decoration: BoxDecoration(color: Theme.of(context).colorScheme.surface, border: Border(bottom: BorderSide(color: Theme.of(context).dividerColor))),
              child: Row(children: [
                Text(_items[_index].$2, style: Theme.of(context).textTheme.titleLarge),
                const Spacer(),
                IconButton(
                  tooltip: tr('Notifications'),
                  onPressed: () => setState(() => _index = 9),
                  icon: Badge(isLabelVisible: unread > 0, label: Text('$unread'), child: const Icon(Icons.notifications_outlined)),
                ),
                const SizedBox(width: 12),
                AuthImage(fileId: user.profileImageId, size: 36, circle: true, fallbackText: user.fullName),
                const SizedBox(width: 8),
                Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(user.fullName, style: const TextStyle(fontWeight: FontWeight.w600)),
                  Text(tr('Administrator'), style: const TextStyle(fontSize: 12)),
                ]),
                const SizedBox(width: 12),
                const LanguageSwitcher(),
                IconButton(tooltip: tr('Sign out'), onPressed: _logout, icon: const Icon(Icons.logout)),
              ]),
            ),
            Expanded(child: _page()),
          ]),
        ),
      ]),
    );
  }
}
