import '../entities/job_machines.dart';
import '../entities/machine_details.dart';
import '../repositories/machines_repository.dart';

/// Corrects the details of a machine of the job. Answers the job's whole list.
class EditMachineDetails {
  final MachinesRepository _repository;

  const EditMachineDetails(this._repository);

  Future<JobMachines> call(String requestId, String requestItemId, MachineDetails details) =>
      _repository.editMachineDetails(requestId, requestItemId, details);
}
