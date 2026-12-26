import 'dart:typed_data';

import '../../../clients/domain/entities/client.dart';
import '../entities/delivery.dart';
import '../entities/job_machines.dart';
import '../entities/machine_details.dart';
import '../entities/machine_form.dart';
import '../entities/machine_type.dart';

/// Methods throw [RequestsFailure] on expected errors, unless they say
/// otherwise.
abstract interface class MachinesRepository {
  /// The machines to inspect on a job, with their certificate progress.
  Future<JobMachines> getMachines(String requestId);

  /// The client's registered machines that are not in the job yet.
  Future<List<ClientMachine>> getAvailableMachines(String requestId);

  /// The kinds of machine the catalogue knows.
  Future<List<MachineType>> getMachineTypes();

  /// Adds one of the client's registered machines to the job. Like the three
  /// changes below, it answers the job's whole list as it now stands and throws
  /// a [MachineChangeFailure].
  Future<JobMachines> addRegisteredMachine(String requestId, String equipmentId);

  /// Adds a new machine to the job by its details.
  Future<JobMachines> addNewMachine(String requestId, MachineDetails details);

  /// Replaces the details of a machine of the job with [details]: what is null
  /// in them is cleared.
  Future<JobMachines> editMachineDetails(String requestId, String requestItemId, MachineDetails details);

  /// Takes a machine out of the job; only before its certificate is started.
  Future<JobMachines> removeMachine(String requestId, String requestItemId);

  /// The details of [machine] to correct, with what the job's list leaves out.
  Future<EditableMachineDetails> getMachineDetails(String requestId, MachineSummary machine);

  /// One machine's whole form in one call.
  Future<MachineForm> getMachineForm(String requestId, String requestItemId);

  /// Saves what the inspector entered (a partial update) and returns the
  /// form as the API now holds it.
  Future<MachineForm> saveMachineForm(
    String requestId,
    String requestItemId,
    MachineFormChanges changes,
  );

  /// Submits the machine's certificate to the technical manager. Throws a
  /// [CertificateIncompleteFailure] listing what is still missing.
  Future<void> submitMachine(String requestId, String requestItemId);

  /// Submits every certificate of the job to the technical manager together,
  /// all or nothing. Throws a [CertificateIncompleteFailure] with one entry per
  /// machine that is not ready ("Machine: what is missing").
  Future<void> submitAllMachines(String requestId);

  /// The technical manager approves every certificate of the job at once —
  /// all or nothing. [signature] is the drawn strokes (flat, 0..1-normalised
  /// `[x, y, ...]` lists), never an image; left out, the API signs with the
  /// one it holds. Throws a [CertificateIncompleteFailure] listing the
  /// machines that have no submitted certificate.
  Future<void> approveAll(
    String requestId, {
    List<List<double>>? signature,
    bool rememberSignature = false,
  });

  /// The technical manager sends the whole job back to its inspector with
  /// [note], and optionally a comment per machine ([machineComments], by
  /// request item id).
  Future<void> returnToInspector(
    String requestId, {
    required String note,
    Map<String, String> machineComments = const {},
  });

  /// The email that would go to the client with the job's certificates.
  Future<DeliveryPreview> getDeliveryPreview(String requestId);

  /// The coordinator hands the job's certificates to the client by email: the
  /// job becomes sent to client. Every part is optional — pass only what the
  /// coordinator edited ([sentTo], up to ten [cc] addresses, [subject], the
  /// text in [message]); the rest is what the preview said. The inspector's
  /// reports go with the certificates unless their ids are in
  /// [excludedReportIds]. Throws a [DeliveryFailure] when the email can't go
  /// out — `emailTooLarge` when the ticked reports make it too big.
  Future<DeliveryResult> deliverToClient(
    String requestId, {
    String? sentTo,
    List<String>? cc,
    String? subject,
    String? message,
    List<String>? excludedReportIds,
  });

  /// The machine's certificate PDF as the API renders it: marked DRAFT until
  /// approved, then the stored final file with its QR code.
  Future<Uint8List> getMachinePdf(String requestId, String requestItemId);

  /// Begins the inspection: accepts the task if needed and moves the job to
  /// in progress. Safe to call again.
  Future<void> startInspection(String requestId);
}
