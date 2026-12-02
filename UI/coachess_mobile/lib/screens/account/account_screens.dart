import 'dart:async';

import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../widgets/stripe_checkout.dart';
import '../coaching/coach_profile_screen.dart';
import '../social/clubs_screen.dart';

class ProfileScreen extends StatefulWidget {
  const ProfileScreen({super.key});

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  final _form = GlobalKey<FormState>();
  late final UserDto _user = context.read<AuthState>().user!;
  late final _first = TextEditingController(text: _user.firstName);
  late final _last = TextEditingController(text: _user.lastName);
  late final _email = TextEditingController(text: _user.email);
  late final _phone = TextEditingController(text: _user.phoneNumber);
  late final _bio = TextEditingController(text: _user.bio);
  late int? _countryId = _user.countryId;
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

  Future<void> _changePhoto() async {
    final id = await uploadPickedImage(context, 'Avatar');
    if (id == null || !mounted) return;
    try {
      final user = UserDto.fromJson(await context.read<ApiClient>().put('/api/users/me/profile-image/$id') as Json);
      if (!mounted) return;
      context.read<AuthState>().updateUser(user);
      showSuccess(context, 'Profilna slika je promijenjena.');
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _save() async {
    setState(() => _error = null);
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      final user = UserDto.fromJson(await context.read<ApiClient>().put('/api/users/me', {
        'firstName': _first.text.trim(),
        'lastName': _last.text.trim(),
        'email': _email.text.trim(),
        'phoneNumber': _phone.text.trim().isEmpty ? null : _phone.text.trim(),
        'countryId': _countryId,
        'bio': _bio.text.trim().isEmpty ? null : _bio.text.trim(),
      }) as Json);
      if (!mounted) return;
      context.read<AuthState>().updateUser(user);
      showSuccess(context, 'Profil je uspješno ažuriran.');
      Navigator.pop(context);
    } on ApiException catch (e) {
      setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthState>().user!;
    return Scaffold(
      appBar: AppBar(title: const Text('Moj profil')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Center(child: AuthImage(fileId: user.profileImageId, circle: true, size: 96, fallbackText: user.fullName)),
          Center(child: TextButton.icon(onPressed: _changePhoto, icon: const Icon(Icons.photo_camera), label: const Text('Promijeni sliku'))),
          Row(mainAxisAlignment: MainAxisAlignment.center, children: [
            Chip(label: Text('ELO ${user.rating}')),
            const SizedBox(width: 8),
            Chip(label: Text('Puzzle ${user.puzzleRating}')),
            if (user.isPremium) ...[const SizedBox(width: 8), Chip(label: Text('Premium do ${Fmt.date(user.premiumUntil!)}'))],
          ]),
          const SizedBox(height: 12),
          TextFormField(controller: _first, decoration: InputDecoration(labelText: 'Ime *', errorText: _error?.field('FirstName')), validator: (v) => Validators.length(v, 2, 50, 'Ime')),
          const SizedBox(height: 12),
          TextFormField(controller: _last, decoration: InputDecoration(labelText: 'Prezime *', errorText: _error?.field('LastName')), validator: (v) => Validators.length(v, 2, 50, 'Prezime')),
          const SizedBox(height: 12),
          TextFormField(controller: _email, keyboardType: TextInputType.emailAddress, decoration: InputDecoration(labelText: 'E-mail *', errorText: _error?.field('Email')), validator: Validators.email),
          const SizedBox(height: 12),
          TextFormField(controller: _phone, keyboardType: TextInputType.phone, decoration: const InputDecoration(labelText: 'Telefon', helperText: 'Format: +387 61 234 567'), validator: Validators.phone),
          const SizedBox(height: 12),
          DropdownButtonFormField<int>(
            initialValue: _countryId,
            decoration: const InputDecoration(labelText: 'Država *'),
            items: [for (final c in _countries) DropdownMenuItem(value: c.id, child: Text(c.name))],
            onChanged: (v) => setState(() => _countryId = v),
            validator: (v) => v == null ? 'Odaberite državu.' : null,
          ),
          const SizedBox(height: 12),
          TextFormField(controller: _bio, maxLines: 3, decoration: const InputDecoration(labelText: 'O meni'), validator: (v) => Validators.optionalMax(v, 1000, 'Opis')),
          if (_error != null && _error!.fieldErrors.isEmpty) Text(_error!.message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
          const SizedBox(height: 16),
          FilledButton(onPressed: _busy ? null : _save, child: const Text('Sačuvaj')),
        ]),
      ),
    );
  }
}

class ChangePasswordScreen extends StatefulWidget {
  const ChangePasswordScreen({super.key});

  @override
  State<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends State<ChangePasswordScreen> {
  final _form = GlobalKey<FormState>();
  final _current = TextEditingController();
  final _new = TextEditingController();
  final _confirm = TextEditingController();
  ApiException? _error;

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    try {
      await context.read<ApiClient>().post('/api/auth/change-password', {'currentPassword': _current.text, 'newPassword': _new.text, 'confirmPassword': _confirm.text});
      if (!mounted) return;
      showSuccess(context, 'Lozinka je uspješno promijenjena.');
      Navigator.pop(context);
    } on ApiException catch (e) {
      setState(() => _error = e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Promjena lozinke')),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            TextFormField(controller: _current, obscureText: true, decoration: InputDecoration(labelText: 'Trenutna lozinka *', errorText: _error?.field('CurrentPassword')), validator: (v) => Validators.required(v, 'Unesite trenutnu lozinku.')),
            const SizedBox(height: 12),
            TextFormField(controller: _new, obscureText: true, decoration: InputDecoration(labelText: 'Nova lozinka *', errorText: _error?.field('NewPassword')), validator: Validators.password),
            const SizedBox(height: 12),
            TextFormField(controller: _confirm, obscureText: true, decoration: const InputDecoration(labelText: 'Potvrda nove lozinke *'), validator: (v) => v != _new.text ? 'Lozinke se ne podudaraju.' : null),
            const SizedBox(height: 16),
            FilledButton(onPressed: _save, child: const Text('Promijeni lozinku')),
          ]),
        ),
      );
}

class MyBookingsScreen extends StatefulWidget {
  const MyBookingsScreen({super.key});

  @override
  State<MyBookingsScreen> createState() => _MyBookingsScreenState();
}

class _MyBookingsScreenState extends State<MyBookingsScreen> {
  List<Booking>? _bookings;
  List<Enrollment> _enrollments = [];

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([_api.get('/api/bookings/mine', query: {'pageSize': 50}), _api.get('/api/group-sessions/enrollments/mine', query: {'pageSize': 50})]);
      setState(() {
        _bookings = PagedResult.fromJson(r[0] as Json, Booking.fromJson).items;
        _enrollments = PagedResult.fromJson(r[1] as Json, Enrollment.fromJson).items;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _cancelEnrollment(Enrollment e) async {
    if (!await confirmAction(context, title: 'Otkazivanje prijave', message: 'Otkazati mjesto na "${e.sessionTitle}"?${e.isPaid ? ' Plaćeni iznos se vraća.' : ''}', confirmLabel: 'Otkaži', destructive: true)) return;
    try {
      await _api.post('/api/group-sessions/enrollments/${e.id}/cancel');
      if (mounted) showSuccess(context, 'Prijava je otkazana.');
      await _load();
    } on ApiException catch (ex) {
      if (mounted) showError(context, ex);
    }
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
        length: 2,
        child: Scaffold(
          appBar: AppBar(title: const Text('Moje rezervacije'), bottom: const TabBar(tabs: [Tab(text: 'Individualni treninzi'), Tab(text: 'Grupne sesije')])),
          body: TabBarView(children: [
            _bookings == null
                ? const LoadingView()
                : _bookings!.isEmpty
                    ? const EmptyView(message: 'Nemate rezervisanih treninga.')
                    : RefreshIndicator(
                        onRefresh: _load,
                        child: ListView(children: [
                          for (final b in _bookings!)
                            ListTile(
                              leading: Icon(b.format == SessionFormat.videoCall ? Icons.videocam_outlined : Icons.description_outlined),
                              title: Text('${b.coachTitleCode ?? ''} ${b.coachName}'.trim()),
                              subtitle: Text('${Fmt.dateTime(b.startsAt)} · ${b.durationMinutes} min · ${Fmt.money(b.priceCents)}${b.isPaid ? ' · Plaćeno' : ''}'),
                              trailing: StatusChip(b.status),
                              onTap: () async {
                                await Navigator.push(context, MaterialPageRoute(builder: (_) => BookingDetailsScreen(bookingId: b.id)));
                                await _load();
                              },
                            ),
                        ]),
                      ),
            _enrollments.isEmpty
                ? const EmptyView(message: 'Nemate prijava na grupne sesije.')
                : ListView(children: [
                    for (final e in _enrollments)
                      ListTile(
                        title: Text(e.sessionTitle),
                        subtitle: Text('${e.coachName} · ${Fmt.dateTime(e.startsAt)}${e.isPaid ? ' · Plaćeno' : ''}'),
                        trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                          StatusChip(e.status),
                          if (e.status == BookingStatus.pending && !e.isPaid)
                            IconButton(
                              tooltip: 'Plati',
                              onPressed: () async {
                                await StripeCheckout.pay(context, purpose: PaymentPurpose.groupSession, referenceId: e.id);
                                await _load();
                              },
                              icon: const Icon(Icons.credit_card),
                            ),
                          if (e.status == BookingStatus.pending || e.status == BookingStatus.confirmed)
                            IconButton(tooltip: 'Otkaži', onPressed: () => _cancelEnrollment(e), icon: const Icon(Icons.cancel_outlined)),
                        ]),
                      ),
                  ]),
          ]),
        ),
      );
}

class BookingDetailsScreen extends StatefulWidget {
  const BookingDetailsScreen({super.key, required this.bookingId});

  final int bookingId;

  @override
  State<BookingDetailsScreen> createState() => _BookingDetailsScreenState();
}

class _BookingDetailsScreenState extends State<BookingDetailsScreen> {
  Booking? _b;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/bookings/${widget.bookingId}');
      setState(() => _b = Booking.fromJson(j as Json));
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _cancel() async {
    final b = _b!;
    if (!await confirmAction(context,
        title: 'Otkazivanje treninga',
        message: 'Otkazati trening ${Fmt.dateTime(b.startsAt)}?${b.isPaid ? ' Iznos od ${Fmt.money(b.priceCents)} biće vraćen putem Stripe-a.' : ''}',
        confirmLabel: 'Otkaži trening',
        destructive: true)) {
      return;
    }
    try {
      await _api.post('/api/bookings/${b.id}/cancel', {});
      if (mounted) showSuccess(context, 'Trening je otkazan.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _pay() async {
    await StripeCheckout.pay(context, purpose: PaymentPurpose.trainingBooking, referenceId: _b!.id);
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    final b = _b;
    return Scaffold(
      appBar: AppBar(title: const Text('Detalji rezervacije')),
      body: b == null
          ? const LoadingView()
          : ListView(padding: const EdgeInsets.all(16), children: [
              Row(children: [Expanded(child: Text(b.coachName, style: Theme.of(context).textTheme.titleLarge)), StatusChip(b.status)]),
              const SizedBox(height: 12),
              InfoRow(icon: Icons.event, label: 'Termin', value: '${Fmt.dateTime(b.startsAt)} (${b.durationMinutes} min)'),
              InfoRow(icon: Icons.category_outlined, label: 'Format', value: b.format.label),
              InfoRow(icon: Icons.euro, label: 'Cijena', value: Fmt.money(b.priceCents)),
              InfoRow(icon: Icons.payments_outlined, label: 'Plaćanje', value: b.isPaid ? 'Plaćeno' : 'Nije plaćeno'),
              if (b.focus != null) InfoRow(icon: Icons.center_focus_strong, label: 'Fokus', value: b.focus!),
              if (b.cancellationReason != null) InfoRow(icon: Icons.info_outline, label: 'Razlog otkazivanja', value: b.cancellationReason!),
              if (b.coachFeedback != null) ...[const SectionTitle('Povratna informacija trenera'), Text(b.coachFeedback!)],
              if (b.pgnText != null) ...[const SectionTitle('Poslani PGN'), Text(b.pgnText!, style: const TextStyle(fontFamily: 'monospace'))],
              const SizedBox(height: 16),
              if (b.status == BookingStatus.pending && !b.isPaid) FilledButton.icon(onPressed: _pay, icon: const Icon(Icons.credit_card), label: const Text('Plati putem Stripe-a')),
              if (b.canReview)
                FilledButton.tonal(
                  onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => CoachProfileScreen(coachId: b.coachProfileId))),
                  child: const Text('Ostavi recenziju treneru'),
                ),
              OutlinedButton(onPressed: b.canCancel ? _cancel : null, child: const Text('Otkaži trening')),
              if (!b.canCancel && (b.status == BookingStatus.pending || b.status == BookingStatus.confirmed))
                const DisabledReason(reason: 'Plaćeni trening se može otkazati najkasnije 24 sata prije početka.'),
              if (b.status == BookingStatus.cancelled || b.status == BookingStatus.completed) const DisabledReason(reason: 'Otkazane i završene rezervacije se ne mogu mijenjati.'),
            ]),
    );
  }
}

class PaymentsScreen extends StatefulWidget {
  const PaymentsScreen({super.key});

  @override
  State<PaymentsScreen> createState() => _PaymentsScreenState();
}

class _PaymentsScreenState extends State<PaymentsScreen> {
  late final PagedLoader<Payment> _loader = PagedLoader((page, size) async {
    final j = await context.read<ApiClient>().get('/api/payments/mine', query: {'page': page, 'pageSize': size});
    return PagedResult.fromJson(j as Json, Payment.fromJson);
  });

  @override
  void initState() {
    super.initState();
    _loader.reload();
  }

  @override
  void dispose() {
    _loader.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Moja plaćanja')),
        body: ListenableBuilder(
          listenable: _loader,
          builder: (context, _) {
            if (_loader.items.isEmpty && _loader.loading) return const LoadingView();
            if (_loader.items.isEmpty) return const EmptyView(message: 'Nemate evidentiranih plaćanja.');
            return ListView(children: [
              for (final p in _loader.items)
                ListTile(
                  leading: const Icon(Icons.receipt_long),
                  title: Text(p.description),
                  subtitle: Text('${Fmt.dateTime(p.createdAt)}${p.refundedAmountCents > 0 ? ' · vraćeno ${Fmt.money(p.refundedAmountCents, p.currency)}' : ''}'),
                  trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
                    Text(Fmt.money(p.amountChargedCents > 0 ? p.amountChargedCents : p.amountCents, p.currency), style: const TextStyle(fontWeight: FontWeight.bold)),
                    StatusChip(p.status),
                  ]),
                ),
              if (_loader.hasMore) TextButton(onPressed: _loader.loadMore, child: const Text('Učitaj još')),
            ]);
          },
        ),
      );
}

class NotificationsScreen extends StatefulWidget {
  const NotificationsScreen({super.key});

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  List<AppNotification>? _items;
  Timer? _timer;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(seconds: 15), (_) => _load());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final j = await _api.get('/api/notifications', query: {'pageSize': 50});
      if (mounted) setState(() => _items = PagedResult.fromJson(j as Json, AppNotification.fromJson).items);
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _markRead(AppNotification n) async {
    try {
      await _api.put('/api/notifications/${n.id}/read');
      await _load();
      if (mounted) await context.read<NotificationPoller>().refresh();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _markAll() async {
    try {
      await _api.put('/api/notifications/read-all');
      await _load();
      if (mounted) await context.read<NotificationPoller>().refresh();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Obavještenja'), actions: [IconButton(tooltip: 'Označi sve pročitano', onPressed: _markAll, icon: const Icon(Icons.done_all))]),
        body: _items == null
            ? const LoadingView()
            : _items!.isEmpty
                ? const EmptyView(message: 'Nema obavještenja.', icon: Icons.notifications_none)
                : RefreshIndicator(
                    onRefresh: _load,
                    child: ListView.separated(
                      itemCount: _items!.length,
                      separatorBuilder: (_, __) => const Divider(height: 1),
                      itemBuilder: (_, i) {
                        final n = _items![i];
                        return ListTile(
                          tileColor: n.isRead ? null : Theme.of(context).colorScheme.primaryContainer.withValues(alpha: 0.3),
                          leading: Icon(n.isRead ? Icons.notifications_none : Icons.notifications_active),
                          title: Text(n.title, style: TextStyle(fontWeight: n.isRead ? FontWeight.normal : FontWeight.bold)),
                          subtitle: Text('${n.message}\n${Fmt.dateTime(n.createdAt)}'),
                          isThreeLine: true,
                          trailing: n.isRead ? null : IconButton(tooltip: 'Označi pročitano', onPressed: () => _markRead(n), icon: const Icon(Icons.mark_email_read_outlined)),
                        );
                      },
                    ),
                  ),
      );
}
