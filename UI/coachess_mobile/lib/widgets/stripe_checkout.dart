import 'package:coachess_core/coachess_core.dart';
import 'package:flutter/material.dart';
import 'package:flutter_stripe/flutter_stripe.dart' as stripe;
import 'package:provider/provider.dart';

class StripeCheckout {
  static bool _configured = false;

  static Future<void> _configure(ApiClient api) async {
    if (_configured) return;
    final config = PaymentConfig.fromJson(await api.get('/api/payments/config') as Json);
    stripe.Stripe.publishableKey = config.publishableKey;
    await stripe.Stripe.instance.applySettings();
    _configured = true;
  }

  static Future<bool> pay(BuildContext context, {required PaymentPurpose purpose, required int referenceId}) async {
    final api = context.read<ApiClient>();
    try {
      await _configure(api);
      final intent = PaymentIntent.fromJson(await api.post('/api/payments', {'purpose': purpose.name, 'referenceId': referenceId}) as Json);
      if (!context.mounted) return false;
      final confirmed = await confirmAction(
        context,
        title: 'Potvrda plaćanja',
        message: '${intent.description}\n\nIznos: ${Fmt.money(intent.amountCents, intent.currency)}\n\nPlaćanje se obrađuje putem Stripe sandbox okruženja.',
        confirmLabel: 'Nastavi na plaćanje',
      );
      if (!confirmed) return false;
      await stripe.Stripe.instance.initPaymentSheet(
        paymentSheetParameters: stripe.SetupPaymentSheetParameters(paymentIntentClientSecret: intent.clientSecret, merchantDisplayName: 'Coachess'),
      );
      await stripe.Stripe.instance.presentPaymentSheet();
      final payment = Payment.fromJson(await api.post('/api/payments/${intent.paymentId}/confirm') as Json);
      if (context.mounted) {
        payment.isPaid
            ? showSuccess(context, 'Plaćanje je uspješno potvrđeno na serveru.')
            : showError(context, ApiException(0, 'Plaćanje se još obrađuje. Status će se ažurirati automatski.'));
      }
      return payment.isPaid;
    } on stripe.StripeException catch (e) {
      if (e.error.code != stripe.FailureCode.Canceled && context.mounted) {
        showError(context, ApiException(0, e.error.localizedMessage ?? 'Plaćanje nije uspjelo.'));
      }
      return false;
    } on ApiException catch (e) {
      if (context.mounted) showError(context, e);
      return false;
    }
  }
}
