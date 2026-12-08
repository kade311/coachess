import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../api/api_client.dart';
import '../i18n/i18n.dart';
import '../models/enums.dart';

class AuthImage extends StatelessWidget {
  const AuthImage({super.key, required this.fileId, this.size = 48, this.circle = false, this.fallbackText, this.fit = BoxFit.cover, this.width, this.height});

  final int? fileId;
  final double size;
  final bool circle;
  final String? fallbackText;
  final BoxFit fit;
  final double? width;
  final double? height;

  @override
  Widget build(BuildContext context) {
    final api = context.read<ApiClient>();
    final w = width ?? size;
    final h = height ?? size;
    final fallback = Container(
      width: w,
      height: h,
      color: Theme.of(context).colorScheme.primaryContainer,
      alignment: Alignment.center,
      child: fallbackText == null
          ? Icon(Icons.image_outlined, color: Theme.of(context).colorScheme.onPrimaryContainer)
          : Text(_initials(fallbackText!), style: TextStyle(fontWeight: FontWeight.bold, color: Theme.of(context).colorScheme.onPrimaryContainer)),
    );
    final image = fileId == null
        ? fallback
        : Image.network(api.fileUrl(fileId!), headers: api.authHeaders, width: w, height: h, fit: fit, errorBuilder: (_, _, _) => fallback);
    return circle ? ClipOval(child: image) : ClipRRect(borderRadius: BorderRadius.circular(8), child: image);
  }

  static String _initials(String text) {
    final parts = text.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
    return parts.take(2).map((p) => p[0].toUpperCase()).join();
  }
}

class LoadingView extends StatelessWidget {
  const LoadingView({super.key});

  @override
  Widget build(BuildContext context) => const Center(child: Padding(padding: EdgeInsets.all(24), child: CircularProgressIndicator()));
}

class ErrorView extends StatelessWidget {
  const ErrorView({super.key, required this.message, this.onRetry});

  final String message;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Icon(Icons.error_outline, size: 40, color: Theme.of(context).colorScheme.error),
            const SizedBox(height: 12),
            Text(message, textAlign: TextAlign.center),
            if (onRetry != null) ...[
              const SizedBox(height: 12),
              OutlinedButton.icon(onPressed: onRetry, icon: const Icon(Icons.refresh), label: Text(tr('Try again'))),
            ],
          ]),
        ),
      );
}

class EmptyView extends StatelessWidget {
  const EmptyView({super.key, required this.message, this.icon = Icons.inbox_outlined});

  final String message;
  final IconData icon;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Icon(icon, size: 40, color: Theme.of(context).colorScheme.outline),
            const SizedBox(height: 8),
            Text(message, textAlign: TextAlign.center),
          ]),
        ),
      );
}

class StatusChip extends StatelessWidget {
  const StatusChip(this.status, {super.key});

  final Enum status;

  @override
  Widget build(BuildContext context) {
    final color = switch (status) {
      BookingStatus.confirmed || VerificationStatus.approved || PaymentStatus.succeeded || TournamentStatus.open || SubscriptionStatus.active || PayoutStatus.paid => Colors.green,
      BookingStatus.completed || TournamentStatus.completed || GroupSessionStatus.completed => Colors.blueGrey,
      BookingStatus.cancelled || VerificationStatus.rejected || PaymentStatus.failed || PaymentStatus.cancelled || TournamentStatus.cancelled || PaymentStatus.refunded => Colors.red,
      TournamentStatus.inProgress || PaymentStatus.partiallyRefunded => Colors.indigo,
      _ => Colors.orange,
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(color: color.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(12), border: Border.all(color: color.withValues(alpha: 0.5))),
      child: Text(status.label, style: TextStyle(color: color.shade800, fontSize: 12, fontWeight: FontWeight.w600)),
    );
  }
}

class SectionTitle extends StatelessWidget {
  const SectionTitle(this.text, {super.key, this.trailing});

  final String text;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(top: 16, bottom: 8),
        child: Row(children: [
          Expanded(child: Text(text, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold))),
          ?trailing,
        ]),
      );
}

class InfoRow extends StatelessWidget {
  const InfoRow({super.key, required this.icon, required this.label, required this.value});

  final IconData icon;
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Icon(icon, size: 18, color: Theme.of(context).colorScheme.primary),
          const SizedBox(width: 8),
          SizedBox(width: 150, child: Text(label, style: const TextStyle(fontWeight: FontWeight.w600))),
          Expanded(child: Text(value)),
        ]),
      );
}

class DisabledReason extends StatelessWidget {
  const DisabledReason({super.key, required this.reason});

  final String reason;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(top: 6),
        child: Row(children: [
          Icon(Icons.info_outline, size: 16, color: Theme.of(context).colorScheme.outline),
          const SizedBox(width: 6),
          Expanded(child: Text(reason, style: TextStyle(color: Theme.of(context).colorScheme.outline, fontSize: 12))),
        ]),
      );
}

Future<bool> confirmAction(BuildContext context, {required String title, required String message, String? confirmLabel, bool destructive = false}) async {
  final result = await showDialog<bool>(
    context: context,
    builder: (ctx) => AlertDialog(
      title: Row(children: [
        Expanded(child: Text(title)),
        IconButton(onPressed: () => Navigator.pop(ctx, false), icon: const Icon(Icons.close), tooltip: tr('Close')),
      ]),
      content: Text(message),
      actions: [
        TextButton(onPressed: () => Navigator.pop(ctx, false), child: Text(tr('Cancel'))),
        FilledButton(
          style: destructive ? FilledButton.styleFrom(backgroundColor: Theme.of(ctx).colorScheme.error) : null,
          onPressed: () => Navigator.pop(ctx, true),
          child: Text(confirmLabel ?? tr('Confirm')),
        ),
      ],
    ),
  );
  return result ?? false;
}

Future<String?> askReason(BuildContext context, {required String title, required String hint, String? confirmLabel, bool required = true}) {
  final controller = TextEditingController();
  final formKey = GlobalKey<FormState>();
  return showDialog<String>(
    context: context,
    builder: (ctx) => AlertDialog(
      title: Row(children: [
        Expanded(child: Text(title)),
        IconButton(onPressed: () => Navigator.pop(ctx), icon: const Icon(Icons.close), tooltip: tr('Close')),
      ]),
      content: Form(
        key: formKey,
        child: SizedBox(
          width: 420,
          child: TextFormField(
            controller: controller,
            maxLines: 4,
            maxLength: 500,
            decoration: InputDecoration(labelText: tr('Reason'), hintText: hint, border: const OutlineInputBorder()),
            validator: (v) {
              final text = v?.trim() ?? '';
              if (!required && text.isEmpty) return null;
              return text.length < 5 ? tr('The reason must have at least 5 characters.') : null;
            },
          ),
        ),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('Cancel'))),
        FilledButton(
          onPressed: () {
            if (formKey.currentState!.validate()) Navigator.pop(ctx, controller.text.trim());
          },
          child: Text(confirmLabel ?? tr('Confirm')),
        ),
      ],
    ),
  );
}

void showError(BuildContext context, Object error) {
  final message = error is ApiException ? error.fullMessage : tr('An unexpected error occurred.');
  ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message), backgroundColor: Theme.of(context).colorScheme.error));
}

void showSuccess(BuildContext context, String message) {
  ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message), backgroundColor: Colors.green.shade700));
}

class PagerBar extends StatelessWidget {
  const PagerBar({super.key, required this.page, required this.pageCount, required this.total, required this.onPage});

  final int page;
  final int pageCount;
  final int total;
  final ValueChanged<int> onPage;

  @override
  Widget build(BuildContext context) => Row(mainAxisAlignment: MainAxisAlignment.end, children: [
        Text(tr('Total: {n}', {'n': total})),
        const SizedBox(width: 16),
        IconButton(onPressed: page > 1 ? () => onPage(page - 1) : null, icon: const Icon(Icons.chevron_left), tooltip: tr('Previous')),
        Text(tr('Page {page} / {count}', {'page': page, 'count': pageCount})),
        IconButton(onPressed: page < pageCount ? () => onPage(page + 1) : null, icon: const Icon(Icons.chevron_right), tooltip: tr('Next')),
      ]);
}

/// Compact EN/BS language picker used in app bars and on the login screens.
class LanguageSwitcher extends StatelessWidget {
  const LanguageSwitcher({super.key, this.color});

  final Color? color;

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: I18n.instance,
        builder: (context, _) => PopupMenuButton<AppLanguage>(
          tooltip: tr('Language'),
          initialValue: I18n.instance.language,
          onSelected: I18n.instance.setLanguage,
          itemBuilder: (_) => [
            for (final l in AppLanguage.values) PopupMenuItem(value: l, child: Text('${l.short}  ${l.nativeName}')),
          ],
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
            child: Row(mainAxisSize: MainAxisSize.min, children: [
              Icon(Icons.language, size: 20, color: color),
              const SizedBox(width: 4),
              Text(I18n.instance.language.short, style: TextStyle(fontWeight: FontWeight.bold, color: color)),
            ]),
          ),
        ),
      );
}
