import '../entities/machine_type.dart';
import '../repositories/machines_repository.dart';

/// The kinds of machine a new one can be. They change rarely, so they are read
/// once and kept for as long as the app runs; a failed (or empty) read is not
/// kept.
class GetMachineTypes {
  final MachinesRepository _repository;

  Future<List<MachineType>>? _types;

  GetMachineTypes(this._repository);

  Future<List<MachineType>> call() => _types ??= _read();

  Future<List<MachineType>> _read() async {
    try {
      final types = await _repository.getMachineTypes();
      if (types.isEmpty) _types = null;
      return types;
    } catch (_) {
      _types = null;
      rethrow;
    }
  }
}
