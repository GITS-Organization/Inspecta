import '../entities/job_machines.dart';
import '../entities/machine_details.dart';
import '../repositories/machines_repository.dart';

/// Reads everything there is to correct about a machine of the job.
class GetMachineDetails {
  final MachinesRepository _repository;

  const GetMachineDetails(this._repository);

  Future<EditableMachineDetails> call(String requestId, MachineSummary machine) =>
      _repository.getMachineDetails(requestId, machine);
}
