import 'dart:async';
import 'dart:io';
import 'dart:typed_data';

import 'package:coachess_core/coachess_core.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';
import 'package:path_provider/path_provider.dart';
import 'package:url_launcher/url_launcher.dart';

class KpiCard extends StatelessWidget {
  const KpiCard({super.key, required this.icon, required this.label, required this.value, this.color});

  final IconData icon;
  final String label;
  final String value;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    final c = color ?? Theme.of(context).colorScheme.primary;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(20),
        child: Row(children: [
          CircleAvatar(backgroundColor: c.withValues(alpha: 0.12), child: Icon(icon, color: c)),
          const SizedBox(width: 16),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(label, style: Theme.of(context).textTheme.bodySmall),
              const SizedBox(height: 4),
              Text(value, style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.bold)),
            ]),
          ),
        ]),
      ),
    );
  }
}

class SearchField extends StatefulWidget {
  const SearchField({super.key, required this.onChanged, this.hint, this.width = 280});

  final ValueChanged<String> onChanged;
  final String? hint;
  final double width;

  @override
  State<SearchField> createState() => _SearchFieldState();
}

class _SearchFieldState extends State<SearchField> {
  Timer? _debounce;

  @override
  void dispose() {
    _debounce?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => SizedBox(
        width: widget.width,
        child: TextField(
          decoration: InputDecoration(prefixIcon: const Icon(Icons.search), hintText: widget.hint ?? tr('Search...')),
          onChanged: (value) {
            _debounce?.cancel();
            _debounce = Timer(const Duration(milliseconds: 400), () => widget.onChanged(value.trim()));
          },
        ),
      );
}

class DialogHeader extends StatelessWidget {
  const DialogHeader(this.title, {super.key});

  final String title;

  @override
  Widget build(BuildContext context) => Row(children: [
        Expanded(child: Text(title, style: Theme.of(context).textTheme.titleLarge)),
        IconButton(onPressed: () => Navigator.pop(context), icon: const Icon(Icons.close), tooltip: tr('Close')),
      ]);
}

Future<void> saveBytes(BuildContext context, Uint8List bytes, String suggestedName, String extension, String label) async {
  final location = await getSaveLocation(suggestedName: suggestedName, acceptedTypeGroups: [XTypeGroup(label: label, extensions: [extension])]);
  if (location == null) return;
  await File(location.path).writeAsBytes(bytes);
  if (context.mounted) showSuccess(context, tr('File saved: {path}', {'path': location.path}));
}

Future<void> openDocument(BuildContext context, ApiClient api, int fileId, String fileName) async {
  try {
    final bytes = await api.getBytes('/api/files/$fileId');
    final dir = await getTemporaryDirectory();
    final file = File('${dir.path}${Platform.pathSeparator}$fileName');
    await file.writeAsBytes(bytes);
    if (!await launchUrl(Uri.file(file.path)) && context.mounted) {
      showError(context, ApiException(0, tr('The document could not be opened. It was saved to: {path}', {'path': file.path})));
    }
  } on ApiException catch (e) {
    if (context.mounted) showError(context, e);
  }
}

Future<({List<int> bytes, String name, String contentType})?> pickImage() async {
  final file = await openFile(acceptedTypeGroups: [XTypeGroup(label: tr('Images (PNG, JPEG)'), extensions: const ['png', 'jpg', 'jpeg'])]);
  if (file == null) return null;
  final name = file.name.toLowerCase();
  return (bytes: await file.readAsBytes(), name: file.name, contentType: name.endsWith('.png') ? 'image/png' : 'image/jpeg');
}

class DateRangeButton extends StatelessWidget {
  const DateRangeButton({super.key, required this.range, required this.onChanged});

  final DateTimeRange range;
  final ValueChanged<DateTimeRange> onChanged;

  @override
  Widget build(BuildContext context) => OutlinedButton.icon(
        icon: const Icon(Icons.date_range),
        label: Text('${Fmt.date(range.start)} – ${Fmt.date(range.end)}'),
        onPressed: () async {
          final picked = await showDateRangePicker(
            context: context,
            firstDate: DateTime(2020),
            lastDate: DateTime.now().add(const Duration(days: 730)),
            initialDateRange: range,
          );
          if (picked != null) onChanged(picked);
        },
      );
}

class DropdownFilter<T> extends StatelessWidget {
  const DropdownFilter({super.key, required this.label, required this.value, required this.items, required this.onChanged, this.width = 200});

  final String label;
  final T? value;
  final Map<T?, String> items;
  final ValueChanged<T?> onChanged;
  final double width;

  @override
  Widget build(BuildContext context) => SizedBox(
        width: width,
        child: DropdownButtonFormField<T?>(
          initialValue: value,
          isExpanded: true,
          decoration: InputDecoration(labelText: label),
          items: items.entries.map((e) => DropdownMenuItem<T?>(value: e.key, child: Text(e.value, overflow: TextOverflow.ellipsis))).toList(),
          onChanged: onChanged,
        ),
      );
}
