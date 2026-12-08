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
    PaymentIntent? intent;
    try {
      await _configure(api);
      intent = PaymentIntent.fromJson(await api.post('/api/payments', {'purpose': purpose.name, 'referenceId': referenceId}) as Json);
      if (!context.mounted) return false;
      final confirmed = await confirmAction(
        context,
        title: tr('Confirm payment'),
        message: '${intent.description}\n\n${tr('Amount: {amount}', {'amount': Fmt.money(intent.amountCents, intent.currency)})}\n\n${tr('The payment is processed in the Stripe sandbox environment.')}',
        confirmLabel: tr('Continue to payment'),
      );
      if (!confirmed) {
        await _abandon(api, intent);
        return false;
      }
      await stripe.Stripe.instance.initPaymentSheet(
        paymentSheetParameters: stripe.SetupPaymentSheetParameters(paymentIntentClientSecret: intent.clientSecret, merchantDisplayName: 'Coachess'),
      );
      await stripe.Stripe.instance.presentPaymentSheet();
      final payment = Payment.fromJson(await api.post('/api/payments/${intent.paymentId}/confirm') as Json);
      if (context.mounted) {
        payment.isPaid
            ? showSuccess(context, tr('Payment confirmed by the server.'))
            : showError(context, ApiException(0, tr('The payment is still being processed. Its status will update automatically.')));
      }
      return payment.isPaid;
    } on stripe.StripeException catch (e) {
      // Closing the payment sheet (or a failed card) must not leave a "pending" payment behind.
      if (intent != null) await _abandon(api, intent);
      if (e.error.code != stripe.FailureCode.Canceled && context.mounted) {
        showError(context, ApiException(0, e.error.localizedMessage ?? tr('The payment failed.')));
      }
      return false;
    } on ApiException catch (e) {
      if (context.mounted) showError(context, e);
      return false;
    }
  }

  static Future<void> _abandon(ApiClient api, PaymentIntent intent) async {
    try {
      await api.post('/api/payments/${intent.paymentId}/abandon');
    } on ApiException {
      // Best effort: the server also treats an unconfirmed intent as unpaid.
    }
  }
}
