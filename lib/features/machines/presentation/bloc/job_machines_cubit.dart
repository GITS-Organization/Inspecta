import 'dart:async';

import 'package:equatable/equatable.dart';
import 'package:flutter_bloc/flutter_bloc.dart';

import '../../../clients/domain/entities/client.dart';
import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/added_machine.dart';
import '../../domain/entities/certificate_incomplete_failure.dart';
import '../../domain/entities/job_machines.dart';
import '../../domain/entities/machine_change_failure.dart';
import '../../domain/entities/machine_details.dart';
import '../../domain/usecases/add_job_machine.dart';
import '../../domain/usecases/edit_machine_details.dart';
import '../../domain/usecases/get_job_machines.dart';
import '../../domain/usecases/remove_job_machine.dart';
import '../../domain/usecases/start_job_inspection.dart';
import '../../domain/usecases/submit_all_machines.dart';

part 'job_machines_state.dart';

/// Backs the screen listing a job's machines: their certificate progress, the
/// "Start inspection" button, and adding, correcting and removing machines.
class JobMachinesCubit extends Cubit<JobMachinesState> {
  /// [JobMachinesState.changingId] while a new machine is being added: it has
  /// no id yet.
  static const newMachineId = 'new';

  final String requestId;
  final GetJobMachines _getMachines;
  final StartJobInspection _startInspection;
  final SubmitAllMachines _submitAll;
  final AddJobMachine _addMachine;
  final EditMachineDetails _editDetails;
  final RemoveJobMachine _removeMachine;

  /// Bumped per fetch so a slow, superseded response can't overwrite a newer
  /// one.
  int _fetch = 0;

  JobMachinesCubit({
    required this.requestId,
    required GetJobMachines getMachines,
    required StartJobInspection startInspection,
    required SubmitAllMachines submitAll,
    required this._addMachine,
    required this._editDetails,
    required this._removeMachine,
  }) : _getMachines = getMachines,
       _startInspection = startInspection,
       _submitAll = submitAll,
       super(const JobMachinesState());

  /// Loads the machines — also the pull-to-refresh and the reload on return
  /// from a machine. A failed reload keeps what is on screen; only a first
  /// load shows the error.
  Future<void> start() async {
    final fetch = ++_fetch;
    try {
      final machines = await _getMachines(requestId);
      if (isClosed || fetch != _fetch) return;
      emit(state.copyWith(status: JobMachinesStatus.ready, machines: machines, clearFailure: true));
    } catch (error) {
      if (isClosed || fetch != _fetch) return;
      if (state.status == JobMachinesStatus.ready) return;
      emit(state.copyWith(status: JobMachinesStatus.error, failure: _codeOf(error)));
    }
  }

  Future<void> retry() {
    emit(state.copyWith(status: JobMachinesStatus.loading, clearFailure: true));
    return start();
  }

  /// Begins the inspection, then reloads the machines. Returns the failure's
  /// code when it didn't work, `null` when it did.
  ///
  /// [JobMachinesState.isStarting] stays up through the reload too: until the
  /// machines come back the screen still offers "Start inspection", so the
  /// button must keep spinning (and ignore taps) rather than flick back to
  /// idle and let the inspection be started twice.
  Future<RequestsFailureCode?> startInspection() async {
    if (state.isStarting) return null;
    emit(state.copyWith(isStarting: true));
    try {
      await _startInspection(requestId);
      // Never throws: a failed reload keeps what is on screen.
      await start();
      return null;
    } catch (error) {
      return _codeOf(error);
    } finally {
      if (!isClosed) emit(state.copyWith(isStarting: false));
    }
  }

  /// Sends every certificate of the job to the technical manager together,
  /// then reloads the machines. Nothing is sent unless every machine is ready:
  /// the outcome then lists what is missing on each one.
  Future<SubmitAllOutcome> submitAll() async {
    if (state.isSubmitting) return const SubmitAllOutcome();
    emit(state.copyWith(isSubmitting: true));
    try {
      await _submitAll(requestId);
      await start();
      return const SubmitAllOutcome(sent: true);
    } on CertificateIncompleteFailure catch (incomplete) {
      return SubmitAllOutcome(problems: incomplete.problems);
    } catch (error) {
      return SubmitAllOutcome(failure: _codeOf(error));
    } finally {
      if (!isClosed) emit(state.copyWith(isSubmitting: false));
    }
  }

  /// Adds one of the client's registered machines to the job.
  Future<MachineChangeOutcome> addRegistered(ClientMachine machine) => _add(
    changingId: machine.id,
    send: () => _addMachine.registered(requestId, machine.id),
    name: machine.name,
    serialNumber: machine.serialNumber,
  );

  /// Adds a new machine, found on site, to the job.
  Future<MachineChangeOutcome> addNew(MachineDetails details) => _add(
    changingId: newMachineId,
    send: () => _addMachine.create(requestId, details),
    name: details.name,
    serialNumber: details.serialNumber,
    quantity: details.quantity,
  );

  Future<MachineChangeOutcome> _add({
    required String changingId,
    required Future<JobMachines> Function() send,
    required String name,
    String? serialNumber,
    int? quantity,
  }) {
    // Held from before the request: whatever is new in its answer was added
    // since.
    final before = {for (final machine in state.machines?.machines ?? const <MachineSummary>[]) machine.requestItemId};
    return _change(
      changingId,
      send,
      added: (after) => findAddedMachine(
        before: before,
        after: after.machines,
        name: name,
        serialNumber: serialNumber,
        quantity: quantity,
      ),
    );
  }

  /// Replaces the details of a machine of the job.
  Future<MachineChangeOutcome> editDetails(String requestItemId, MachineDetails details) =>
      _change(requestItemId, () => _editDetails(requestId, requestItemId, details));

  /// Takes a machine out of the job.
  Future<MachineChangeOutcome> remove(String requestItemId) =>
      _change(requestItemId, () => _removeMachine(requestId, requestItemId));

  /// Sends one change and shows the list it answers with. A second one while
  /// the first is on its way (a double tap) is dropped, so nothing is added
  /// twice.
  Future<MachineChangeOutcome> _change(
    String changingId,
    Future<JobMachines> Function() send, {
    MachineSummary? Function(JobMachines after)? added,
  }) async {
    if (state.isChanging) return const MachineChangeOutcome();
    emit(state.copyWith(changingId: changingId));
    try {
      final machines = await send();
      final outcome = MachineChangeOutcome(done: true, added: added?.call(machines));
      if (isClosed) return outcome;
      // A reload that was already on its way is older than this answer.
      _fetch++;
      emit(
        state.copyWith(
          status: JobMachinesStatus.ready,
          machines: machines,
          clearFailure: true,
          clearChanging: true,
        ),
      );
      return outcome;
    } catch (error) {
      final failure = error is MachineChangeFailure
          ? error
          : const MachineChangeFailure(MachineChangeFailureCode.unknown);
      if (!isClosed) {
        emit(state.copyWith(clearChanging: true));
        if (failure.isListStale) unawaited(start());
      }
      return MachineChangeOutcome(failure: failure);
    }
  }

  static RequestsFailureCode _codeOf(Object error) =>
      error is RequestsFailure ? error.code : RequestsFailureCode.unknown;
}

/// How adding, correcting or removing a machine ended: [done], or a [failure].
/// Neither when a second tap arrived while one was already running.
class MachineChangeOutcome {
  final bool done;

  /// The machine that was added, to open its certificate. Null when it can't be
  /// told apart for certain in the list.
  final MachineSummary? added;
  final MachineChangeFailure? failure;

  const MachineChangeOutcome({this.done = false, this.added, this.failure});
}

/// How "Submit all" ended: [sent], or [problems] (what each unready machine
/// still needs), or a [failure] of another kind. All empty when a second tap
/// arrived while one was already running.
class SubmitAllOutcome {
  final bool sent;
  final List<String> problems;
  final RequestsFailureCode? failure;

  const SubmitAllOutcome({this.sent = false, this.problems = const [], this.failure});
}
