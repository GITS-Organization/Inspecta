import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/base/safe_request_handler.dart';
import '../../../../core/error/api_error_handler.dart';
import '../../../clients/domain/entities/client.dart';
import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/entities/certificate_incomplete_failure.dart';
import '../../domain/entities/delivery.dart';
import '../../domain/entities/delivery_failure.dart';
import '../../domain/entities/job_machines.dart';
import '../../domain/entities/machine_change_failure.dart';
import '../../domain/entities/machine_details.dart';
import '../../domain/entities/machine_form.dart';
import '../../domain/entities/machine_type.dart';
import '../../domain/repositories/machines_repository.dart';
import '../datasources/machines_api_client_services.dart';
import '../models/machine_bodies.dart';
import '../models/machines_parser.dart';

class MachinesRepositoryImpl implements MachinesRepository {
  static const _safeApi = SafeApi();

  final MachinesApiClientServices _api;

  const MachinesRepositoryImpl(this._api);

  @override
  Future<JobMachines> getMachines(String requestId) async {
    final result = await _safeApi(
      () async => MachinesParser.jobMachines(
        await _api.getMachines(requestId) as Map<String, dynamic>,
      ),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<List<ClientMachine>> getAvailableMachines(String requestId) async {
    final result = await _safeApi(
      () async => MachinesParser.availableMachines(await _api.getAvailableMachines(requestId)),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<List<MachineType>> getMachineTypes() async {
    final result = await _safeApi(() async => MachinesParser.machineTypes(await _api.getMachineTypes()));
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<JobMachines> addRegisteredMachine(String requestId, String equipmentId) =>
      _change(() => _api.addMachine(requestId, {'equipmentId': equipmentId}));

  @override
  Future<JobMachines> addNewMachine(String requestId, MachineDetails details) =>
      _change(() => _api.addMachine(requestId, NewMachineBody(details).toJson()));

  @override
  Future<JobMachines> editMachineDetails(String requestId, String requestItemId, MachineDetails details) =>
      _change(() => _api.editMachineDetails(requestId, requestItemId, EditMachineBody(details).toJson()));

  @override
  Future<JobMachines> removeMachine(String requestId, String requestItemId) =>
      _change(() => _api.removeMachine(requestId, requestItemId));

  /// Sends a change of the job's machines, which answers with the whole list.
  Future<JobMachines> _change(Future<dynamic> Function() request) async {
    final result = await _safeApi(
      () async => MachinesParser.jobMachines(await request() as Map<String, dynamic>),
      mapError: _changeFailureOf,
    );
    return result.fold((data) => data, (f) => throw f is MachineChangeFailure ? f : _changeFailureFrom(f));
  }

  /// A refused change, told by its status and the body's `code`, with the API's
  /// own `detail`. Null when the server never answered.
  static MachineChangeFailure? _changeFailureOf(Object error) {
    if (error is! DioException || error.response == null) return null;
    final data = error.response?.data;
    final detail = data is Map && data['detail'] is String ? (data['detail'] as String).trim() : '';
    final code = switch ((error.response?.statusCode, data is Map ? data['code'] : null)) {
      (400, _) => MachineChangeFailureCode.badRequest,
      (401 || 403, _) => MachineChangeFailureCode.permissionDenied,
      (409, 'machine_already_in_job') => MachineChangeFailureCode.alreadyInJob,
      (409, 'certificate_locked') => MachineChangeFailureCode.certificateLocked,
      (409, 'machine_already_started') => MachineChangeFailureCode.alreadyStarted,
      (409, 'job_not_open') => MachineChangeFailureCode.jobNotOpen,
      (409, 'conflict') => MachineChangeFailureCode.conflict,
      (409, _) => MachineChangeFailureCode.refused,
      _ => MachineChangeFailureCode.unknown,
    };
    return MachineChangeFailure(code, detail: detail.isEmpty ? null : detail);
  }

  static MachineChangeFailure _changeFailureFrom(Object error) => MachineChangeFailure(
    ApiErrorHandler.classify(error) == ApiErrorKind.network
        ? MachineChangeFailureCode.network
        : MachineChangeFailureCode.unknown,
  );

  @override
  Future<EditableMachineDetails> getMachineDetails(String requestId, MachineSummary machine) async {
    final result = await _safeApi(
      () async => MachinesParser.requestItem(
        await _api.getRequest(requestId) as Map<String, dynamic>,
        machine.requestItemId,
      ),
    );
    final item = result.fold((data) => data, (f) {
      final failure = _mapError(f);
      // Trying again can help here. Otherwise (the user may not read the
      // request) carry on with what the list says.
      if (failure.code == RequestsFailureCode.network) throw failure;
      return null;
    });
    final location = item?.location ?? machine.location;
    return EditableMachineDetails(
      MachineDetails(
        name: machine.name,
        quantity: machine.quantity < 1 ? 1 : machine.quantity,
        serialNumber: machine.serialNumber,
        capacity: machine.capacity,
        manufacturer: machine.manufacturer,
        model: machine.model,
        location: location,
        type: item == null ? machine.type : item.type,
        issueDescription: item?.issueDescription,
      ),
      locationKnown: item != null || location != null,
    );
  }

  @override
  Future<MachineForm> getMachineForm(String requestId, String requestItemId) async {
    final result = await _safeApi(
      () async => MachinesParser.machineForm(
        await _api.getMachineForm(requestId, requestItemId) as Map<String, dynamic>,
      ),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<MachineForm> saveMachineForm(
    String requestId,
    String requestItemId,
    MachineFormChanges changes,
  ) async {
    final result = await _safeApi(
      () async => MachinesParser.machineForm(
        await _api.saveMachineForm(requestId, requestItemId, SaveMachineBody(changes).toJson())
            as Map<String, dynamic>,
      ),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<void> submitMachine(String requestId, String requestItemId) async {
    final result = await _safeApi<void>(
      () => _api.submitMachine(requestId, requestItemId),
      mapError: _incompleteOf,
    );
    result.fold((_) {}, (f) => throw f is CertificateIncompleteFailure ? f : _mapError(f));
  }

  @override
  Future<void> submitAllMachines(String requestId) async {
    final result = await _safeApi<void>(
      () => _api.submitAll(requestId),
      mapError: _incompleteOf,
    );
    result.fold((_) {}, (f) => throw f is CertificateIncompleteFailure ? f : _mapError(f));
  }

  /// The 409 `certificate_incomplete` answer, with its `problems` list.
  static CertificateIncompleteFailure? _incompleteOf(Object error) => _problemsOf(error, 'certificate_incomplete');

  /// The 409 `job_not_ready` answer to an approve-all, with its `problems`
  /// list: a machine has no submitted certificate.
  static CertificateIncompleteFailure? _notReadyOf(Object error) => _problemsOf(error, 'job_not_ready');

  static CertificateIncompleteFailure? _problemsOf(Object error, String code) {
    if (error is! DioException || error.response?.statusCode != 409) return null;
    final data = error.response?.data;
    if (data is! Map || data['code'] != code) return null;
    final problems = data['problems'];
    return CertificateIncompleteFailure([
      if (problems is List)
        for (final problem in problems)
          if (_problemText(problem) case final text? when text.isNotEmpty) text,
    ]);
  }

  /// One problem as the API sends it: a sentence, or an object carrying one.
  static String? _problemText(Object? problem) {
    final text = problem is Map ? problem['message'] ?? problem['label'] : problem;
    return text?.toString().trim();
  }

  @override
  Future<void> approveAll(
    String requestId, {
    List<List<double>>? signature,
    bool rememberSignature = false,
  }) async {
    // The body is optional: without a signature the API signs with the one
    // it already holds.
    final body = <String, dynamic>{
      if (signature != null && signature.isNotEmpty) ...{
        'signature': jsonEncode(signature),
        'rememberSignature': rememberSignature,
      },
    };
    final result = await _safeApi<void>(
      () => _api.approveAll(requestId, body),
      mapError: _notReadyOf,
    );
    result.fold((_) {}, (f) => throw f is CertificateIncompleteFailure ? f : _mapError(f));
  }

  @override
  Future<void> returnToInspector(
    String requestId, {
    required String note,
    Map<String, String> machineComments = const {},
  }) async {
    final body = <String, dynamic>{
      'note': note,
      if (machineComments.isNotEmpty)
        'machines': [
          for (final entry in machineComments.entries) {'requestItemId': entry.key, 'comment': entry.value},
        ],
    };
    final result = await _safeApi<void>(() => _api.returnToInspector(requestId, body));
    result.fold((_) {}, (f) => throw _mapError(f));
  }

  @override
  Future<DeliveryPreview> getDeliveryPreview(String requestId) async {
    final result = await _safeApi(
      () async => MachinesParser.deliveryPreview(await _api.getDeliveryPreview(requestId) as Map<String, dynamic>),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<DeliveryResult> deliverToClient(
    String requestId, {
    String? sentTo,
    List<String>? cc,
    String? subject,
    String? message,
    List<String>? excludedReportIds,
  }) async {
    // Every part is optional: what is left out is what the preview said. With
    // no `excludedReportIds` every report goes.
    final body = <String, dynamic>{
      if (sentTo != null && sentTo.isNotEmpty) 'sentTo': sentTo,
      if (cc != null) 'cc': cc,
      if (subject != null && subject.isNotEmpty) 'subject': subject,
      if (message != null && message.isNotEmpty) 'message': message,
      if (excludedReportIds != null && excludedReportIds.isNotEmpty) 'excludedReportIds': excludedReportIds,
    };
    final result = await _safeApi(
      () async => MachinesParser.deliveryResult(await _api.deliverToClient(requestId, body)),
      mapError: _deliveryFailureOf,
    );
    return result.fold((data) => data, (f) => throw f is DeliveryFailure ? f : _deliveryFailureFrom(f));
  }

  /// The answers a delivery has of its own: 400 a wrong address, 409
  /// `no_recipient` nobody to send to, 502 the mail server refused. Anything
  /// else (null) is classified like every other call.
  static DeliveryFailure? _deliveryFailureOf(Object error) {
    if (error is! DioException) return null;
    final data = error.response?.data;
    return switch (error.response?.statusCode) {
      400 => const DeliveryFailure(DeliveryFailureCode.invalidAddress),
      409 when data is Map && data['code'] == 'no_recipient' => const DeliveryFailure(DeliveryFailureCode.noRecipient),
      409 when data is Map && data['code'] == 'email_too_large' => const DeliveryFailure(
        DeliveryFailureCode.emailTooLarge,
      ),
      502 => const DeliveryFailure(DeliveryFailureCode.mailRefused),
      _ => null,
    };
  }

  DeliveryFailure _deliveryFailureFrom(Object error) => DeliveryFailure(switch (_mapError(error).code) {
    RequestsFailureCode.permissionDenied => DeliveryFailureCode.permissionDenied,
    RequestsFailureCode.network => DeliveryFailureCode.network,
    RequestsFailureCode.conflict => DeliveryFailureCode.conflict,
    RequestsFailureCode.unknown => DeliveryFailureCode.unknown,
  });

  @override
  Future<Uint8List> getMachinePdf(String requestId, String requestItemId) async {
    final result = await _safeApi(
      () async => Uint8List.fromList(await _api.getMachinePdf(requestId, requestItemId)),
    );
    return result.fold((data) => data, (f) => throw _mapError(f));
  }

  @override
  Future<void> startInspection(String requestId) async {
    final result = await _safeApi<void>(() => _api.startInspection(requestId));
    result.fold((_) {}, (f) => throw _mapError(f));
  }

  RequestsFailure _mapError(Object error) {
    if (error is RequestsFailure) return error;
    return RequestsFailure(switch (ApiErrorHandler.classify(error)) {
      ApiErrorKind.permissionDenied => RequestsFailureCode.permissionDenied,
      ApiErrorKind.conflict => RequestsFailureCode.conflict,
      ApiErrorKind.network => RequestsFailureCode.network,
      ApiErrorKind.unknown => RequestsFailureCode.unknown,
    });
  }
}
