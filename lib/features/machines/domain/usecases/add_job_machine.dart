import '../entities/job_machines.dart';
import '../entities/machine_details.dart';
import '../repositories/machines_repository.dart';

/// Adds a machine found on site to a job: one of the client's registered
/// machines, or a new one by its details. Both answer the job's whole list.
class AddJobMachine {
  final MachinesRepository _repository;

  const AddJobMachine(this._repository);

  Future<JobMachines> registered(String requestId, String equipmentId) =>
      _repository.addRegisteredMachine(requestId, equipmentId);

  Future<JobMachines> create(String requestId, MachineDetails details) =>
      _repository.addNewMachine(requestId, details);
}
