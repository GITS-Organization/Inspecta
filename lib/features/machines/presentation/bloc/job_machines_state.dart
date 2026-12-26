part of 'job_machines_cubit.dart';

enum JobMachinesStatus { loading, ready, error }

class JobMachinesState extends Equatable {
  final JobMachinesStatus status;
  final JobMachines? machines;
  final RequestsFailureCode? failure;

  /// "Start inspection" is in flight.
  final bool isStarting;

  /// "Submit all" is in flight.
  final bool isSubmitting;

  /// What a change of the job's machines is being sent for: the id of the
  /// machine being added, corrected or removed ([JobMachinesCubit.newMachineId]
  /// for a new one). Null while nothing is being sent.
  final String? changingId;

  const JobMachinesState({
    this.status = JobMachinesStatus.loading,
    this.machines,
    this.failure,
    this.isStarting = false,
    this.isSubmitting = false,
    this.changingId,
  });

  /// One change at a time.
  bool get isChanging => changingId != null;

  JobMachinesState copyWith({
    JobMachinesStatus? status,
    JobMachines? machines,
    RequestsFailureCode? failure,
    bool clearFailure = false,
    bool? isStarting,
    bool? isSubmitting,
    String? changingId,
    bool clearChanging = false,
  }) {
    return JobMachinesState(
      status: status ?? this.status,
      machines: machines ?? this.machines,
      failure: clearFailure ? null : (failure ?? this.failure),
      isStarting: isStarting ?? this.isStarting,
      isSubmitting: isSubmitting ?? this.isSubmitting,
      changingId: clearChanging ? null : (changingId ?? this.changingId),
    );
  }

  @override
  List<Object?> get props => [status, machines, failure, isStarting, isSubmitting, changingId];
}
