import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:open_filex/open_filex.dart';
import 'package:path_provider/path_provider.dart';

import '../../../../core/consts/app_colors.dart';
import '../../../../core/consts/app_text_styles.dart';
import '../../../../core/framework/mtoast.dart';
import '../../../../core/shared/m_notice.dart';
import '../../../../core/widgets/pdf_preview_page.dart';
import '../../../../l10n/app_localizations.dart';
import '../../domain/entities/job_report.dart';

/// Text files above this size are handed to another app instead of being laid
/// out here (a 10 MB CSV in one scroll view is slow to draw).
const _maxInlineTextBytes = 512 * 1024;

/// Shows a downloaded report: an image or a text file in a page of its own, a
/// PDF in the app's PDF preview, and Word, Excel, PowerPoint and anything else
/// in whichever app on the device opens it. In a browser there is no such app,
/// so those files are saved (downloaded) instead.
///
/// [onSave] saves a copy of the file; the pages offer it from their top bar.
Future<void> openJobReport(
  BuildContext context, {
  required JobReport report,
  required Uint8List bytes,
  required Future<void> Function() onSave,
}) {
  switch (report.kind) {
    case JobReportKind.pdf:
      return PdfPreviewPage.open(
        context,
        title: report.fileName,
        subtitle: report.machineName,
        fileName: report.extension == 'pdf' ? report.fileName : '${report.fileName}.pdf',
        build: () async => bytes,
      );
    case JobReportKind.image:
      return _push(context, _ImagePreviewPage(report: report, bytes: bytes, onSave: onSave));
    case JobReportKind.text when bytes.length <= _maxInlineTextBytes:
      return _push(context, _TextPreviewPage(report: report, bytes: bytes, onSave: onSave));
    case JobReportKind.text:
    case JobReportKind.other:
      return _openInAnotherApp(report, bytes, onSave, AppLocalizations.of(context)!.reportsOpenFailed);
  }
}

Future<void> _push(BuildContext context, Widget page) {
  return Navigator.of(context).push(MaterialPageRoute<void>(fullscreenDialog: true, builder: (_) => page));
}

/// Writes the file to the app's cache under its own name (the extension is how
/// the system picks the app) and asks the system to open it.
Future<void> _openInAnotherApp(
  JobReport report,
  Uint8List bytes,
  Future<void> Function() onSave,
  String failureMessage,
) async {
  if (kIsWeb) return onSave();

  try {
    final cache = await getTemporaryDirectory();
    final separator = Platform.pathSeparator;
    final folder = Directory(
      [cache.path, 'job_reports', report.id.replaceAll(RegExp(r'[^A-Za-z0-9_-]'), '_')].join(separator),
    );
    await folder.create(recursive: true);
    final file = File('${folder.path}$separator${_safeFileName(report.fileName)}');
    await file.writeAsBytes(bytes, flush: true);

    final result = await OpenFilex.open(file.path);
    if (result.type != ResultType.done) MToast.showError(message: failureMessage);
  } catch (error, stack) {
    debugPrint('Opening report failed: $error\n$stack');
    MToast.showError(message: failureMessage);
  }
}

/// [fileName] without characters a file system or `cmd start` would trip on,
/// keeping its extension.
String _safeFileName(String fileName) {
  final cleaned = fileName.replaceAll(RegExp(r'[<>:"/\\|?*&%^\x00-\x1F]'), '_').trim();
  return cleaned.isEmpty || cleaned == '.' || cleaned == '..' ? 'report' : cleaned;
}

/// A viewer's top bar: close, the file's name (with its machine above it) and
/// a save button.
class _ViewerBar extends StatelessWidget {
  final JobReport report;
  final Future<void> Function() onSave;

  const _ViewerBar({required this.report, required this.onSave});

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    ButtonStyle square() => IconButton.styleFrom(
      fixedSize: const Size.square(44),
      backgroundColor: AppColours.surfaceMuted,
      foregroundColor: AppColours.ink,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
    );

    return Container(
      color: Colors.white,
      padding: EdgeInsetsDirectional.fromSTEB(20, MediaQuery.paddingOf(context).top + 12, 20, 16),
      child: Row(
        children: [
          IconButton(
            onPressed: () => Navigator.of(context).maybePop(),
            tooltip: MaterialLocalizations.of(context).closeButtonTooltip,
            style: square(),
            icon: const Icon(Icons.close_rounded, size: 24),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                if (report.machineName != null)
                  Text(report.machineName!, maxLines: 1, overflow: TextOverflow.ellipsis, style: AppTextStyles.caption),
                Text(
                  report.fileName,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: AppTextStyles.cardTitle.copyWith(fontSize: 18),
                ),
              ],
            ),
          ),
          const SizedBox(width: 12),
          IconButton(
            onPressed: onSave,
            tooltip: t.reportsSaveTooltip,
            style: square(),
            icon: const Icon(Icons.download_rounded, size: 24),
          ),
        ],
      ),
    );
  }
}

/// An image, drawn at its natural proportions: pinch to zoom, drag to pan.
class _ImagePreviewPage extends StatelessWidget {
  final JobReport report;
  final Uint8List bytes;
  final Future<void> Function() onSave;

  const _ImagePreviewPage({required this.report, required this.bytes, required this.onSave});

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.dark,
      child: Scaffold(
        backgroundColor: AppColours.background,
        body: Column(
          children: [
            _ViewerBar(report: report, onSave: onSave),
            Expanded(
              child: InteractiveViewer(
                minScale: 1,
                maxScale: 6,
                child: Center(
                  child: Image.memory(
                    bytes,
                    fit: BoxFit.contain,
                    errorBuilder: (_, _, _) => Padding(
                      padding: const EdgeInsets.all(24),
                      child: MNotice(type: MNoticeType.error, message: t.reportsImageFailed),
                    ),
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// A TXT or CSV file as selectable text.
class _TextPreviewPage extends StatelessWidget {
  final JobReport report;
  final Uint8List bytes;
  final Future<void> Function() onSave;

  const _TextPreviewPage({required this.report, required this.bytes, required this.onSave});

  @override
  Widget build(BuildContext context) {
    // Files from Excel and Notepad often start with a byte-order mark, which
    // would show as a stray character.
    final text = utf8.decode(bytes, allowMalformed: true).replaceFirst('﻿', '');

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.dark,
      child: Scaffold(
        backgroundColor: AppColours.background,
        body: Column(
          children: [
            _ViewerBar(report: report, onSave: onSave),
            Expanded(
              child: SingleChildScrollView(
                padding: EdgeInsets.fromLTRB(20, 16, 20, 16 + MediaQuery.paddingOf(context).bottom),
                child: SelectableText(
                  text,
                  style: AppTextStyles.body.copyWith(
                    fontFamily: 'monospace',
                    fontFamilyFallback: const ['Consolas', 'Menlo', 'Courier'],
                    fontSize: 13,
                    height: 1.45,
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
