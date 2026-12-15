import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:inspecta/features/job_reports/domain/entities/job_report.dart';
import 'package:inspecta/features/job_reports/presentation/widgets/job_report_viewer.dart';
import 'package:inspecta/l10n/app_localizations.dart';

/// A 1x1 transparent PNG.
final _png = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
);

/// A page with one button that opens [report] through [openJobReport].
Widget _app(JobReport report, Uint8List bytes, {required Future<void> Function() onSave}) {
  return MaterialApp(
    localizationsDelegates: AppLocalizations.localizationsDelegates,
    supportedLocales: AppLocalizations.supportedLocales,
    home: Builder(
      builder: (context) => Scaffold(
        body: TextButton(
          onPressed: () => openJobReport(context, report: report, bytes: bytes, onSave: onSave),
          child: const Text('open'),
        ),
      ),
    ),
  );
}

void main() {
  testWidgets('an image opens in a zoomable page with its name and a save button', (tester) async {
    var saved = 0;
    final report = JobReport(id: 'f1', fileName: 'Weld photo.png', sizeBytes: _png.length, machineName: 'Crane');

    await tester.pumpWidget(_app(report, _png, onSave: () async => saved++));
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();

    expect(find.byType(InteractiveViewer), findsOneWidget);
    expect(find.byType(Image), findsOneWidget);
    expect(find.text('Weld photo.png'), findsOneWidget);
    expect(find.text('Crane'), findsOneWidget);

    await tester.tap(find.byTooltip('Save a copy'));
    expect(saved, 1);

    await tester.tap(find.byTooltip('Close'));
    await tester.pumpAndSettle();
    expect(find.byType(InteractiveViewer), findsNothing);
  });

  testWidgets('a text file shows its content, without a byte-order mark', (tester) async {
    final bytes = Uint8List.fromList([0xEF, 0xBB, 0xBF, ...utf8.encode('reading,value\nP1,42')]);
    final report = JobReport(id: 'f2', fileName: 'readings.csv', sizeBytes: bytes.length);

    await tester.pumpWidget(_app(report, bytes, onSave: () async {}));
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();

    final text = tester.widget<SelectableText>(find.byType(SelectableText));
    expect(text.data, 'reading,value\nP1,42');
  });
}
