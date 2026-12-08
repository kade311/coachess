import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../coaching/group_sessions_screen.dart';
import '../learn/content_screens.dart';
import '../social/clubs_screen.dart';
import '../social/friends_screen.dart';
import '../tournaments_screen.dart';
import 'account_screens.dart';
import 'coach_panel_screen.dart';
import 'premium_screen.dart';

class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  void _open(BuildContext context, Widget screen) => Navigator.push(context, MaterialPageRoute(builder: (_) => screen));

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    final unread = context.watch<NotificationPoller>().unread;
    return Scaffold(
      appBar: AppBar(title: Text(tr('More')), actions: const [LanguageSwitcher(), SizedBox(width: 8)]),
      body: ListView(children: [
        ListTile(
          contentPadding: const EdgeInsets.all(16),
          leading: AuthImage(fileId: user.profileImageId, circle: true, size: 60, fallbackText: user.fullName),
          title: Text(user.fullName, style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 18)),
          subtitle: Text('@${user.username} · ELO ${user.rating}${user.isPremium ? ' · Premium' : ''}'),
          trailing: const Icon(Icons.edit),
          onTap: () => _open(context, const ProfileScreen()),
        ),
        const Divider(),
        ListTile(
          leading: const Icon(Icons.notifications_outlined),
          title: Text(tr('Notifications')),
          trailing: unread > 0 ? Badge(label: Text('$unread')) : null,
          onTap: () => _open(context, const NotificationsScreen()),
        ),
        ListTile(leading: const Icon(Icons.event_note_outlined), title: Text(tr('My bookings')), onTap: () => _open(context, const MyBookingsScreen())),
        ListTile(leading: const Icon(Icons.groups_2_outlined), title: Text(tr('Group sessions')), onTap: () => _open(context, const GroupSessionsScreen())),
        ListTile(leading: const Icon(Icons.emoji_events_outlined), title: Text(tr('Tournaments')), onTap: () => _open(context, const TournamentsScreen())),
        ListTile(leading: const Icon(Icons.groups_outlined), title: Text(tr('Clubs')), onTap: () => _open(context, const ClubsScreen())),
        ListTile(leading: const Icon(Icons.people_outline), title: Text(tr('Friends')), onTap: () => _open(context, const FriendsScreen())),
        ListTile(leading: const Icon(Icons.ondemand_video_outlined), title: Text(tr('Video guides')), onTap: () => _open(context, const VideoGuidesScreen())),
        ListTile(leading: const Icon(Icons.workspace_premium_outlined), title: const Text('Coachess Premium'), onTap: () => _open(context, const PremiumScreen())),
        ListTile(leading: const Icon(Icons.receipt_long_outlined), title: Text(tr('My payments')), onTap: () => _open(context, const PaymentsScreen())),
        ListTile(
          leading: const Icon(Icons.school_outlined),
          title: Text(user.isCoach ? tr('Coach panel') : tr('Become a coach')),
          onTap: () => _open(context, const CoachPanelScreen()),
        ),
        ListTile(leading: const Icon(Icons.lock_reset), title: Text(tr('Change password')), onTap: () => _open(context, const ChangePasswordScreen())),
        const Divider(),
        ListTile(
          leading: const Icon(Icons.logout, color: Colors.red),
          title: Text(tr('Sign out')),
          onTap: () async {
            if (await confirmAction(context, title: tr('Sign out'), message: tr('Do you want to sign out?'), confirmLabel: tr('Sign out')) && context.mounted) {
              await context.read<AuthState>().logout();
            }
          },
        ),
      ]),
    );
  }
}
