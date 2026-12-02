import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../widgets/stripe_checkout.dart';

class PremiumScreen extends StatefulWidget {
  const PremiumScreen({super.key});

  @override
  State<PremiumScreen> createState() => _PremiumScreenState();
}

class _PremiumScreenState extends State<PremiumScreen> {
  List<SubscriptionPlan> _plans = [];
  Subscription? _current;
  SubscriptionPlan? _selected;
  bool _busy = false;

  ApiClient get _api => context.read<ApiClient>();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final r = await Future.wait([_api.get('/api/subscription-plans/active'), _api.get('/api/subscriptions/current')]);
      setState(() {
        _plans = (r[0] as List).map((e) => SubscriptionPlan.fromJson(e as Json)).toList();
        _current = r[1] == null ? null : Subscription.fromJson(r[1] as Json);
        _selected ??= _plans.where((p) => p.interval == SubscriptionInterval.yearly).firstOrNull ?? _plans.firstOrNull;
      });
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _subscribe() async {
    setState(() => _busy = true);
    try {
      final subscription = Subscription.fromJson(await _api.post('/api/subscriptions', {'subscriptionPlanId': _selected!.id}) as Json);
      if (!mounted) return;
      final paid = await StripeCheckout.pay(context, purpose: PaymentPurpose.subscription, referenceId: subscription.id);
      if (paid && mounted) {
        await context.read<AuthState>().refreshUser();
        if (mounted) showSuccess(context, 'Dobrodošli u Coachess Premium!');
      }
      await _load();
    } on ApiException catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final monthly = _plans.where((p) => p.interval == SubscriptionInterval.monthly).firstOrNull;
    return Scaffold(
      appBar: AppBar(title: const Text('Coachess Premium')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Icon(Icons.workspace_premium, size: 64, color: Colors.amber.shade700),
        Text('Coachess Premium', textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.bold)),
        const SizedBox(height: 8),
        if (_current != null)
          Card(
            color: Colors.green.shade50,
            child: ListTile(
              leading: const Icon(Icons.check_circle, color: Colors.green),
              title: Text('Aktivna pretplata: ${_current!.planName}'),
              subtitle: Text('Vrijedi do ${_current!.endsAt == null ? '-' : Fmt.date(_current!.endsAt!)}. Novi plan se nadovezuje na postojeći.'),
            ),
          ),
        const SectionTitle('Pogodnosti'),
        for (final b in const [
          'Neograničene dnevne zagonetke i vježbe završnica',
          'Potpun pristup svim video vodičima i premium kursevima',
          'Besplatan ulaz na odabrane premium turnire',
          'Detaljne ML preporuke i analiza slabosti',
        ])
          ListTile(dense: true, leading: const Icon(Icons.check, color: Colors.green), title: Text(b)),
        const SectionTitle('Odaberite plan'),
        RadioGroup<int>(
          groupValue: _selected?.id,
          onChanged: (id) => setState(() => _selected = _plans.firstWhere((p) => p.id == id)),
          child: Column(children: [
            for (final p in _plans)
              Card(
                child: RadioListTile<int>(
                  value: p.id,
                  title: Text('${p.name} – ${Fmt.money(p.priceCents)} / ${p.interval == SubscriptionInterval.monthly ? 'mjesec' : 'godina'}'),
                  subtitle: Text([
                    if (p.description != null) p.description!,
                    if (p.interval == SubscriptionInterval.yearly && monthly != null)
                      'Ušteda: ${Fmt.money(monthly.priceCents * 12 - p.priceCents)} godišnje (${Fmt.money((p.priceCents / 12).round())}/mj.)',
                  ].join('\n')),
                ),
              ),
          ]),
        ),
        const SizedBox(height: 12),
        FilledButton.icon(
          onPressed: _busy || _selected == null ? null : _subscribe,
          icon: const Icon(Icons.credit_card),
          label: const Padding(padding: EdgeInsets.all(12), child: Text('Pretplati se putem Stripe-a')),
        ),
        const DisabledReason(reason: 'Naplata se vrši jednokratno za odabrani period; cijenu određuje server iz kataloga.'),
      ]),
    );
  }
}
