import '../entities/job_machines.dart';
import '../repositories/machines_repository.dart';

/// Takes a machine out of the job, while its certificate wasn't started.
/// Answers the job's whole list.
class RemoveJobMachine {
  final MachinesRepository _repository;

  const RemoveJobMachine(this._repository);

  Future<JobMachines> call(String requestId, String requestItemId) =>
      _repository.removeMachine(requestId, requestItemId);
}
