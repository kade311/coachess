import 'dart:io';
import 'dart:typed_data';

import 'package:coachess_core/coachess_core.dart';
import 'package:pdf/pdf.dart';
import 'package:pdf/widgets.dart' as pw;
import 'package:printing/printing.dart';

class PdfReports {
  static Future<pw.ThemeData> _theme() async {
    final regular = File(r'C:\Windows\Fonts\arial.ttf');
    final bold = File(r'C:\Windows\Fonts\arialbd.ttf');
    if (await regular.exists() && await bold.exists()) {
      return pw.ThemeData.withFont(
        base: pw.Font.ttf((await regular.readAsBytes()).buffer.asByteData()),
        bold: pw.Font.ttf((await bold.readAsBytes()).buffer.asByteData()),
      );
    }
    return pw.ThemeData.withFont(base: await PdfGoogleFonts.notoSansRegular(), bold: await PdfGoogleFonts.notoSansBold());
  }

  static pw.Widget _header(String title, DateTime from, DateTime to, DateTime generatedAt, String admin) => pw.Column(crossAxisAlignment: pw.CrossAxisAlignment.start, children: [
        pw.Row(mainAxisAlignment: pw.MainAxisAlignment.spaceBetween, children: [
          pw.Text('COACHESS', style: pw.TextStyle(fontSize: 20, fontWeight: pw.FontWeight.bold, color: PdfColor.fromHex('#2E5E4E'))),
          pw.Text('Službeni izvještaj', style: const pw.TextStyle(fontSize: 10)),
        ]),
        pw.Divider(),
        pw.Text(title, style: pw.TextStyle(fontSize: 16, fontWeight: pw.FontWeight.bold)),
        pw.SizedBox(height: 4),
        pw.Text('Period: ${Fmt.date(from)} – ${Fmt.date(to)}'),
        pw.Text('Generisano: ${Fmt.dateTime(generatedAt)} · Generisao: $admin'),
        pw.SizedBox(height: 16),
      ]);

  static pw.Widget _summary(List<(String, String)> items) => pw.Wrap(spacing: 12, runSpacing: 8, children: [
        for (final (label, value) in items)
          pw.Container(
            width: 120,
            padding: const pw.EdgeInsets.all(8),
            decoration: pw.BoxDecoration(border: pw.Border.all(color: PdfColors.grey400), borderRadius: pw.BorderRadius.circular(4)),
            child: pw.Column(crossAxisAlignment: pw.CrossAxisAlignment.start, children: [
              pw.Text(label, style: const pw.TextStyle(fontSize: 8, color: PdfColors.grey700)),
              pw.SizedBox(height: 4),
              pw.Text(value, style: pw.TextStyle(fontSize: 12, fontWeight: pw.FontWeight.bold)),
            ]),
          ),
      ]);

  static pw.Widget _footer(pw.Context context) =>
      pw.Align(alignment: pw.Alignment.centerRight, child: pw.Text('Stranica ${context.pageNumber} od ${context.pagesCount}', style: const pw.TextStyle(fontSize: 8)));

  static Future<Uint8List> tournaments(TournamentReport report, String admin) async {
    final doc = pw.Document(theme: await _theme());
    doc.addPage(pw.MultiPage(
      pageFormat: PdfPageFormat.a4.landscape,
      footer: _footer,
      build: (_) => [
        _header('Izvještaj o turnirima, prijavljenim igračima, prihodima i nagradnom fondu', report.from, report.to, report.generatedAt, admin),
        _summary([
          ('Broj turnira', '${report.tournamentCount}'),
          ('Potvrđenih igrača', '${report.totalPlayers}'),
          ('Prihod od kotizacija', Fmt.money(report.totalRevenueCents)),
          ('Nagradni fond', Fmt.money(report.totalPrizeFundCents)),
        ]),
        pw.SizedBox(height: 16),
        pw.TableHelper.fromTextArray(
          headerStyle: pw.TextStyle(fontWeight: pw.FontWeight.bold, color: PdfColors.white, fontSize: 9),
          headerDecoration: pw.BoxDecoration(color: PdfColor.fromHex('#2E5E4E')),
          cellStyle: const pw.TextStyle(fontSize: 9),
          headers: ['Turnir', 'Format', 'Kontrola', 'Početak', 'Status', 'Igrači', 'Kotizacija', 'Prihod', 'Nagradni fond'],
          data: [
            for (final r in report.rows)
              [r.name, r.formatName, r.timeControlName, Fmt.dateTime(r.startsAt), r.status.label, '${r.confirmedPlayers}/${r.maxPlayers}', Fmt.money(r.entryFeeCents), Fmt.money(r.revenueCents), Fmt.money(r.prizeFundCents)],
          ],
        ),
        if (report.rows.isEmpty) pw.Padding(padding: const pw.EdgeInsets.all(12), child: pw.Text('U odabranom periodu nema turnira.')),
      ],
    ));
    return doc.save();
  }

  static Future<Uint8List> finance(FinanceReport report, String admin) async {
    final doc = pw.Document(theme: await _theme());
    doc.addPage(pw.MultiPage(
      pageFormat: PdfPageFormat.a4,
      footer: _footer,
      build: (_) => [
        _header('Finansijski izvještaj – Stripe uplate, provizije i isplate trenerima', report.from, report.to, report.generatedAt, admin),
        _summary([
          ('Bruto naplaćeno', Fmt.money(report.grossCents)),
          ('Refundirano', Fmt.money(report.refundedCents)),
          ('Neto provizija platforme', Fmt.money(report.platformFeeCents)),
          ('Isplate trenerima', Fmt.money(report.coachPayoutCents)),
        ]),
        pw.SizedBox(height: 16),
        pw.Text('Prihod po tipu usluge', style: pw.TextStyle(fontWeight: pw.FontWeight.bold)),
        pw.SizedBox(height: 6),
        pw.TableHelper.fromTextArray(
          headerStyle: pw.TextStyle(fontWeight: pw.FontWeight.bold, color: PdfColors.white, fontSize: 9),
          headerDecoration: pw.BoxDecoration(color: PdfColor.fromHex('#2E5E4E')),
          cellStyle: const pw.TextStyle(fontSize: 9),
          headers: ['Tip usluge', 'Broj uplata', 'Bruto', 'Refundirano', 'Provizija'],
          data: [for (final r in report.byPurpose) [r.purpose.label, '${r.count}', Fmt.money(r.grossCents), Fmt.money(r.refundedCents), Fmt.money(r.platformFeeCents)]],
        ),
        pw.SizedBox(height: 16),
        pw.Text('Isplate po treneru', style: pw.TextStyle(fontWeight: pw.FontWeight.bold)),
        pw.SizedBox(height: 6),
        pw.TableHelper.fromTextArray(
          headerStyle: pw.TextStyle(fontWeight: pw.FontWeight.bold, color: PdfColors.white, fontSize: 9),
          headerDecoration: pw.BoxDecoration(color: PdfColor.fromHex('#2E5E4E')),
          cellStyle: const pw.TextStyle(fontSize: 9),
          headers: ['Trener', 'Broj sesija', 'Ukupna isplata', 'Na čekanju'],
          data: [for (final r in report.byCoach) [r.coachName, '${r.sessions}', Fmt.money(r.payoutCents), Fmt.money(r.pendingPayoutCents)]],
        ),
      ],
    ));
    return doc.save();
  }
}
