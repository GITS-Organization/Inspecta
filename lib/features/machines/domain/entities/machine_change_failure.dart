import '../../../../core/error/failure.dart';

enum MachineChangeFailureCode {
  /// 400: the type is not in the list, the quantity is not valid, or the
  /// picked machine was archived.
  badRequest,

  /// 409 `machine_already_in_job`: the serial number is already in this job.
  alreadyInJob,

  /// 409 `conflict`: the chosen registered machine is already in the job.
  conflict,

  /// 409 `certificate_locked`: the machine's certificate was submitted.
  certificateLocked,

  /// 409 `machine_already_started`: its certificate was started, so it can't be
  /// removed.
  alreadyStarted,

  /// 409 `job_not_open`: the job was already submitted.
  jobNotOpen,

  /// A 409 with any other code.
  refused,
  permissionDenied,

  /// No answer came back. The change may still have been made.
  network,
  unknown,
}

/// Adding, correcting or removing a machine of a job didn't work. [detail] is
/// the API's own explanation, when it gave one.
class MachineChangeFailure extends Failure {
  final MachineChangeFailureCode code;
  final String? detail;

  const MachineChangeFailure(this.code, {this.detail});

  /// The job isn't what the screen shows any more, or may not be: read it
  /// again.
  bool get isListStale =>
      code != MachineChangeFailureCode.badRequest && code != MachineChangeFailureCode.permissionDenied;

  @override
  String toString() => 'MachineChangeFailure(${code.name})';
}
