import 'package:equatable/equatable.dart';
import 'package:flutter_bloc/flutter_bloc.dart';

import '../../../clients/domain/entities/client.dart';
import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/usecases/get_available_machines.dart';

enum AvailableMachinesStatus { loading, ready, error }

class AvailableMachinesState extends Equatable {
  final AvailableMachinesStatus status;
  final List<ClientMachine> machines;
  final RequestsFailureCode? failure;

  const AvailableMachinesState({
    this.status = AvailableMachinesStatus.loading,
    this.machines = const [],
    this.failure,
  });

  @override
  List<Object?> get props => [status, machines, failure];
}

/// Backs the "client's machines" choice of the Add machine screen: the
/// registered machines that are not in the job yet.
class AvailableMachinesCubit extends Cubit<AvailableMachinesState> {
  final String requestId;
  final GetAvailableMachines _getAvailable;

  AvailableMachinesCubit({required this.requestId, required this._getAvailable})
    : super(const AvailableMachinesState());

  Future<void> load() async {
    emit(const AvailableMachinesState());
    try {
      final machines = await _getAvailable(requestId);
      if (isClosed) return;
      emit(AvailableMachinesState(status: AvailableMachinesStatus.ready, machines: machines));
    } catch (error) {
      if (isClosed) return;
      emit(
        AvailableMachinesState(
          status: AvailableMachinesStatus.error,
          failure: error is RequestsFailure ? error.code : RequestsFailureCode.unknown,
        ),
      );
    }
  }
}
