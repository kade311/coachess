import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../widgets/stripe_checkout.dart';

class BookingScreen extends StatefulWidget {
  const BookingScreen({super.key, required this.coach});

  final CoachDetails coach;

  @override
  State<BookingScreen> createState() => _BookingScreenState();
}

class _BookingScreenState extends State<BookingScreen> {
  final _form = GlobalKey<FormState>();
  final _focus = TextEditingController();
  final _pgn = TextEditingController();
  DateTime _date = DateTime.now().add(const Duration(days: 1));
  int _duration = 60;
  SessionFormat _format = SessionFormat.videoCall;
  List<TimeSlot>? _slots;
  TimeSlot? _slot;
  bool _busy = false;
  ApiException? _error;

  @override
  void initState() {
    super.initState();
    _loadSlots();
  }

  Future<void> _loadSlots() async {
    setState(() {
      _slots = null;
      _slot = null;
    });
    try {
      final d = '${_date.year}-${_date.month.toString().padLeft(2, '0')}-${_date.day.toString().padLeft(2, '0')}';
      final j = await context.read<ApiClient>().get('/api/coaches/${widget.coach.id}/slots', query: {'date': d, 'durationMinutes': _duration});
      setState(() => _slots = (j as List).map((e) => TimeSlot.fromJson(e as Json)).toList());
    } on ApiException catch (e) {
      setState(() {
        _slots = [];
        _error = e;
      });
    }
  }

  int get _price => (widget.coach.sessionPriceCents * _duration / 60).round();

  Future<void> _book() async {
    setState(() => _error = null);
    if (_slot == null) {
      setState(() => _error = ApiException(400, tr('Select a free time slot.')));
      return;
    }
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      final j = await context.read<ApiClient>().post('/api/bookings', {
        'coachProfileId': widget.coach.id,
        'startsAt': _slot!.startsAt.toUtc().toIso8601String(),
        'durationMinutes': _duration,
        'format': _format.name,
        'focus': _focus.text.trim().isEmpty ? null : _focus.text.trim(),
        'pgnText': _format == SessionFormat.pgnAnalysis ? _pgn.text.trim() : null,
      });
      final booking = Booking.fromJson(j as Json);
      if (!mounted) return;
      final paid = await StripeCheckout.pay(context, purpose: PaymentPurpose.trainingBooking, referenceId: booking.id);
      if (!mounted) return;
      if (paid) {
        await showDialog(
          context: context,
          builder: (ctx) => AlertDialog(
            icon: const Icon(Icons.check_circle, color: Colors.green, size: 48),
            title: Text(tr('Paid – lesson confirmed')),
            content: Text(tr('Your lesson with {coach} is confirmed for {date}.', {'coach': widget.coach.fullName, 'date': Fmt.dateTime(booking.startsAt)})),
            actions: [FilledButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('OK')))],
          ),
        );
      } else {
        showError(context, ApiException(0, tr('The booking was saved as "Pending". Pay for it within 30 minutes under "My bookings".')));
      }
      if (mounted) Navigator.pop(context);
    } on ApiException catch (e) {
      setState(() => _error = e);
      await _loadSlots();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final days = List.generate(14, (i) => DateTime.now().add(Duration(days: i + 1)));
    return Scaffold(
      appBar: AppBar(title: Text(tr('Book a lesson'))),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: AuthImage(fileId: widget.coach.profileImageId, circle: true, size: 48, fallbackText: widget.coach.fullName),
            title: Text('${widget.coach.fideTitleCode ?? ''} ${widget.coach.fullName}'.trim()),
            subtitle: Text(tr('{price} per session (60 min)', {'price': Fmt.money(widget.coach.sessionPriceCents)})),
          ),
          SectionTitle(tr('Date')),
          SizedBox(
            height: 72,
            child: ListView(scrollDirection: Axis.horizontal, children: [
              for (final d in days)
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                    label: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text([tr('Mon'), tr('Tue'), tr('Wed'), tr('Thu'), tr('Fri'), tr('Sat'), tr('Sun')][d.weekday - 1]),
                      Text('${d.day}.${d.month}.', style: const TextStyle(fontWeight: FontWeight.bold)),
                    ]),
                    selected: d.day == _date.day && d.month == _date.month,
                    onSelected: (_) {
                      _date = d;
                      _loadSlots();
                    },
                  ),
                ),
            ]),
          ),
          SectionTitle(tr('Duration')),
          SegmentedButton<int>(
            segments: const [ButtonSegment(value: 60, label: Text('60 min')), ButtonSegment(value: 90, label: Text('90 min')), ButtonSegment(value: 120, label: Text('120 min'))],
            selected: {_duration},
            onSelectionChanged: (s) {
              _duration = s.first;
              _loadSlots();
            },
          ),
          SectionTitle(tr('Free time slots (your local time)')),
          if (_slots == null)
            const LoadingView()
          else if (_slots!.isEmpty)
            Text(tr('The coach has no free slots on the selected day. Pick another date.'))
          else
            Wrap(spacing: 8, runSpacing: 8, children: [
              for (final s in _slots!)
                ChoiceChip(
                  label: Text(Fmt.time(s.startsAt)),
                  selected: _slot == s,
                  onSelected: s.isAvailable ? (_) => setState(() => _slot = s) : null,
                  tooltip: s.isAvailable ? null : tr('The slot is taken'),
                ),
            ]),
          SectionTitle(tr('Lesson format')),
          RadioGroup<SessionFormat>(
            groupValue: _format,
            onChanged: (v) => setState(() => _format = v!),
            child: Column(children: [
              for (final f in SessionFormat.values)
                RadioListTile<SessionFormat>(
                  contentPadding: EdgeInsets.zero,
                  value: f,
                  title: Text(f.label),
                  subtitle: Text(f == SessionFormat.videoCall ? tr('Interactive live lesson') : tr('Send a game and the coach returns an annotated analysis')),
                ),
            ]),
          ),
          TextFormField(
            controller: _focus,
            maxLines: 2,
            decoration: InputDecoration(labelText: tr('Session focus / note'), hintText: tr('e.g. opening analysis, help with endgames')),
            validator: (v) => Validators.optionalMax(v, 500, tr('Focus')),
          ),
          if (_format == SessionFormat.pgnAnalysis) ...[
            const SizedBox(height: 12),
            TextFormField(
              controller: _pgn,
              maxLines: 6,
              decoration: InputDecoration(labelText: tr('Game PGN *'), hintText: '1. e4 e5 2. Nf3 ...', errorText: _error?.field('PgnText')),
              validator: (v) => _format == SessionFormat.pgnAnalysis ? Validators.length(v, 10, 20000, 'PGN') : null,
            ),
          ],
          const SizedBox(height: 16),
          Card(
            child: ListTile(
              title: Text(tr('Total to pay')),
              subtitle: Text(_slot == null ? tr('No slot selected') : '${Fmt.dateTime(_slot!.startsAt)} · $_duration min'),
              trailing: Text(Fmt.money(_price), style: Theme.of(context).textTheme.titleLarge),
            ),
          ),
          if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.fullMessage, style: TextStyle(color: Theme.of(context).colorScheme.error))),
          const SizedBox(height: 12),
          FilledButton.icon(
            onPressed: _busy || _slot == null ? null : _book,
            icon: const Icon(Icons.credit_card),
            label: Padding(padding: EdgeInsets.all(12), child: Text(tr('Continue to Stripe payment'))),
          ),
          if (_slot == null) DisabledReason(reason: tr('Select a free slot to continue.')),
          DisabledReason(reason: tr('The booking is confirmed only after the server has processed the payment.')),
        ]),
      ),
    );
  }
}
