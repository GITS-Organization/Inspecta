import '../../../clients/domain/entities/client.dart';
import '../repositories/machines_repository.dart';

/// The client's registered machines that are not in the job yet.
class GetAvailableMachines {
  final MachinesRepository _repository;

  const GetAvailableMachines(this._repository);

  Future<List<ClientMachine>> call(String requestId) => _repository.getAvailableMachines(requestId);
}
