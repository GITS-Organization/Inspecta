import 'package:equatable/equatable.dart';
import 'package:flutter_bloc/flutter_bloc.dart';

import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/entities/job_machines.dart';
import '../../domain/entities/machine_details.dart';
import '../../domain/usecases/get_machine_details.dart';

/// Loading while both are null.
class MachineDetailsState extends Equatable {
  final EditableMachineDetails? details;
  final RequestsFailureCode? failure;

  const MachineDetailsState({this.details, this.failure});

  @override
  List<Object?> get props => [details, failure];
}

/// Reads the details of one machine before they are corrected. The job's list
/// doesn't hold all of them, and saving clears whatever isn't sent back.
class MachineDetailsCubit extends Cubit<MachineDetailsState> {
  final String requestId;
  final MachineSummary machine;
  final GetMachineDetails _getDetails;

  MachineDetailsCubit({required this.requestId, required this.machine, required this._getDetails})
    : super(const MachineDetailsState());

  Future<void> load() async {
    emit(const MachineDetailsState());
    try {
      final details = await _getDetails(requestId, machine);
      if (!isClosed) emit(MachineDetailsState(details: details));
    } catch (error) {
      if (isClosed) return;
      emit(MachineDetailsState(failure: error is RequestsFailure ? error.code : RequestsFailureCode.unknown));
    }
  }
}
