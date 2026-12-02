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
      setState(() => _error = ApiException(400, 'Odaberite slobodan termin.'));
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
            title: const Text('Plaćeno – trening potvrđen'),
            content: Text('Trening sa ${widget.coach.fullName} je potvrđen za ${Fmt.dateTime(booking.startsAt)}.'),
            actions: [FilledButton(onPressed: () => Navigator.pop(ctx), child: const Text('U redu'))],
          ),
        );
      } else {
        showError(context, ApiException(0, 'Rezervacija je sačuvana kao "Na čekanju". Platite je u roku od 30 minuta u sekciji "Moje rezervacije".'));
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
      appBar: AppBar(title: const Text('Zakazivanje treninga')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: AuthImage(fileId: widget.coach.profileImageId, circle: true, size: 48, fallbackText: widget.coach.fullName),
            title: Text('${widget.coach.fideTitleCode ?? ''} ${widget.coach.fullName}'.trim()),
            subtitle: Text('${Fmt.money(widget.coach.sessionPriceCents)} po sesiji (60 min)'),
          ),
          const SectionTitle('Datum'),
          SizedBox(
            height: 72,
            child: ListView(scrollDirection: Axis.horizontal, children: [
              for (final d in days)
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                    label: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(const ['Pon', 'Uto', 'Sri', 'Čet', 'Pet', 'Sub', 'Ned'][d.weekday - 1]),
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
          const SectionTitle('Trajanje'),
          SegmentedButton<int>(
            segments: const [ButtonSegment(value: 60, label: Text('60 min')), ButtonSegment(value: 90, label: Text('90 min')), ButtonSegment(value: 120, label: Text('120 min'))],
            selected: {_duration},
            onSelectionChanged: (s) {
              _duration = s.first;
              _loadSlots();
            },
          ),
          const SectionTitle('Slobodni termini (vaše lokalno vrijeme)'),
          if (_slots == null)
            const LoadingView()
          else if (_slots!.isEmpty)
            const Text('Trener nema slobodnih termina za odabrani dan. Odaberite drugi datum.')
          else
            Wrap(spacing: 8, runSpacing: 8, children: [
              for (final s in _slots!)
                ChoiceChip(
                  label: Text(Fmt.time(s.startsAt)),
                  selected: _slot == s,
                  onSelected: s.isAvailable ? (_) => setState(() => _slot = s) : null,
                  tooltip: s.isAvailable ? null : 'Termin je zauzet',
                ),
            ]),
          const SectionTitle('Format rada'),
          RadioGroup<SessionFormat>(
            groupValue: _format,
            onChanged: (v) => setState(() => _format = v!),
            child: Column(children: [
              for (final f in SessionFormat.values)
                RadioListTile<SessionFormat>(
                  contentPadding: EdgeInsets.zero,
                  value: f,
                  title: Text(f.label),
                  subtitle: Text(f == SessionFormat.videoCall ? 'Interaktivni trening uživo' : 'Pošaljite partiju, trener vraća komentarisanu analizu'),
                ),
            ]),
          ),
          TextFormField(
            controller: _focus,
            maxLines: 2,
            decoration: const InputDecoration(labelText: 'Fokus sesije / napomena', hintText: 'npr. analiza otvaranja, pomoć pri završnicama'),
            validator: (v) => Validators.optionalMax(v, 500, 'Fokus'),
          ),
          if (_format == SessionFormat.pgnAnalysis) ...[
            const SizedBox(height: 12),
            TextFormField(
              controller: _pgn,
              maxLines: 6,
              decoration: InputDecoration(labelText: 'PGN partije *', hintText: '1. e4 e5 2. Nf3 ...', errorText: _error?.field('PgnText')),
              validator: (v) => _format == SessionFormat.pgnAnalysis ? Validators.length(v, 10, 20000, 'PGN') : null,
            ),
          ],
          const SizedBox(height: 16),
          Card(
            child: ListTile(
              title: const Text('Ukupno za plaćanje'),
              subtitle: Text(_slot == null ? 'Termin nije odabran' : '${Fmt.dateTime(_slot!.startsAt)} · $_duration min'),
              trailing: Text(Fmt.money(_price), style: Theme.of(context).textTheme.titleLarge),
            ),
          ),
          if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!.fullMessage, style: TextStyle(color: Theme.of(context).colorScheme.error))),
          const SizedBox(height: 12),
          FilledButton.icon(
            onPressed: _busy || _slot == null ? null : _book,
            icon: const Icon(Icons.credit_card),
            label: const Padding(padding: EdgeInsets.all(12), child: Text('Nastavi na Stripe plaćanje')),
          ),
          if (_slot == null) const DisabledReason(reason: 'Odaberite slobodan termin da biste nastavili.'),
          const DisabledReason(reason: 'Rezervacija se smatra potvrđenom tek nakon uspješne obrade uplate na serveru.'),
        ]),
      ),
    );
  }
}
