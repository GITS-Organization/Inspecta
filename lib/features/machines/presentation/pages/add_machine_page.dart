import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:skeletonizer/skeletonizer.dart';

import '../../../../core/consts/app_colors.dart';
import '../../../../core/framework/mtoast.dart';
import '../../../../core/shared/m_notice.dart';
import '../../../../core/widgets/app_segmented_filter.dart';
import '../../../../core/widgets/banner_art.dart';
import '../../../../injection.dart';
import '../../../../l10n/app_localizations.dart';
import '../../../clients/domain/entities/client.dart';
import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/entities/job_machines.dart';
import '../../domain/entities/machine_change_failure.dart';
import '../../domain/usecases/get_machine_types.dart';
import '../bloc/available_machines_cubit.dart';
import '../bloc/job_machines_cubit.dart';
import '../widgets/available_machines_list.dart';
import '../widgets/machine_change_labels.dart';
import '../widgets/machine_details_form.dart';
import '../widgets/machine_widgets.dart';

enum _Choice { client, fresh }

/// Where the inspector adds a machine found on site: one the client already has
/// registered, or a new one. Open it with [open], which resolves with the
/// machine that was added (to fill in its certificate), or null.
class AddMachinePage extends StatefulWidget {
  final String clientName;

  const AddMachinePage({super.key, required this.clientName});

  /// [jobMachines] is the cubit of the list the machine is added to.
  static Future<MachineSummary?> open(
    BuildContext context, {
    required JobMachinesCubit jobMachines,
    required String clientName,
  }) => Navigator.of(context).push(
    MaterialPageRoute<MachineSummary>(
      builder: (_) => MultiBlocProvider(
        providers: [
          BlocProvider.value(value: jobMachines),
          BlocProvider(create: (_) => getIt<AvailableMachinesCubit>(param1: jobMachines.requestId)..load()),
        ],
        child: AddMachinePage(clientName: clientName),
      ),
    ),
  );

  @override
  State<AddMachinePage> createState() => _AddMachinePageState();
}

class _AddMachinePageState extends State<AddMachinePage> {
  /// What the inspector picked; until then the first choice is open.
  _Choice? _picked;

  /// Goes back to the list, unless the inspector already did while the machine
  /// was being sent.
  void _leave([MachineSummary? added]) {
    if (mounted && (ModalRoute.of(context)?.isCurrent ?? false)) Navigator.of(context).pop(added);
  }

  Future<void> _send(Future<MachineChangeOutcome> Function(JobMachinesCubit cubit) add) async {
    final t = AppLocalizations.of(context)!;
    final outcome = await add(context.read<JobMachinesCubit>());
    final failure = outcome.failure;
    if (outcome.done) {
      MToast.showSuccess(message: outcome.added == null ? t.machineAddedOpenFromList : t.machineAddedMessage);
      _leave(outcome.added);
    } else if (failure != null) {
      MToast.showError(message: failure.text(t));
      if (!mounted) return;
      switch (failure.code) {
        // Nothing more to do here: the list, read again, shows why.
        case MachineChangeFailureCode.jobNotOpen || MachineChangeFailureCode.conflict:
          _leave();
        // The picked machine was archived, perhaps.
        case MachineChangeFailureCode.badRequest when _choiceNow == _Choice.client:
          context.read<AvailableMachinesCubit>().load();
        default:
          break;
      }
    }
  }

  /// The client's machines come first when there are some — or when they could
  /// not be read, so that isn't taken for "none".
  static bool _clientFirst(AvailableMachinesState state) =>
      state.machines.isNotEmpty || state.status == AvailableMachinesStatus.error;

  _Choice get _choiceNow =>
      _picked ?? (_clientFirst(context.read<AvailableMachinesCubit>().state) ? _Choice.client : _Choice.fresh);

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.dark,
      child: Scaffold(
        backgroundColor: AppColours.background,
        body: Column(
          children: [
            MachinesHeader(eyebrow: widget.clientName, title: t.addMachineAction, style: AppBannerStyle.ringsCompact),
            const SizedBox(height: 12),
            Expanded(
              child: BlocBuilder<AvailableMachinesCubit, AvailableMachinesState>(
                builder: (context, available) {
                  // Which choice comes first isn't known until the list is read.
                  if (available.status == AvailableMachinesStatus.loading && _picked == null) {
                    return const _ListSkeleton();
                  }
                  final client = AppSegment(
                    value: _Choice.client,
                    label: t.addMachineClientTab,
                    count: available.machines.length,
                  );
                  final fresh = AppSegment(value: _Choice.fresh, label: t.addMachineNewTab);
                  final choice = _choiceNow;

                  return Column(
                    children: [
                      AppSegmentedFilter<_Choice>(
                        segments: _clientFirst(available) ? [client, fresh] : [fresh, client],
                        selected: choice,
                        onChanged: (choice) => setState(() => _picked = choice),
                      ),
                      const SizedBox(height: 12),
                      Expanded(
                        child: BlocBuilder<JobMachinesCubit, JobMachinesState>(
                          builder: (context, job) => IndexedStack(
                            // Both stay alive, so going to look at the other
                            // choice loses nothing that was typed.
                            index: choice.index,
                            sizing: StackFit.expand,
                            children: [
                              _clientMachines(context, available, job),
                              MachineDetailsForm(
                                loadTypes: getIt<GetMachineTypes>().call,
                                submitLabel: t.addMachineAction,
                                sending: job.isChanging,
                                onSubmit: (details) => _send((cubit) => cubit.addNew(details)),
                              ),
                            ],
                          ),
                        ),
                      ),
                    ],
                  );
                },
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _clientMachines(BuildContext context, AvailableMachinesState available, JobMachinesState job) {
    final t = AppLocalizations.of(context)!;
    return switch (available.status) {
      AvailableMachinesStatus.loading => const _ListSkeleton(),
      AvailableMachinesStatus.error => Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          children: [
            MNotice(
              type: MNoticeType.error,
              message: available.failure == RequestsFailureCode.network ? t.errorNetwork : t.availableMachinesError,
            ),
            const SizedBox(height: 16),
            OutlinedButton(onPressed: context.read<AvailableMachinesCubit>().load, child: Text(t.retry)),
          ],
        ),
      ),
      AvailableMachinesStatus.ready => AvailableMachinesList(
        machines: available.machines,
        addingId: job.changingId,
        enabled: !job.isChanging,
        onAdd: (machine) => _send((cubit) => cubit.addRegistered(machine)),
      ),
    };
  }
}

/// The client's machines while they load.
class _ListSkeleton extends StatelessWidget {
  static const _placeholder = ClientMachine(
    id: 'placeholder',
    name: 'Forklift Truck',
    serialNumber: 'SN-000000',
    capacity: '3 Tons',
    manufacturer: 'Manufacturer',
    model: 'Model',
  );

  const _ListSkeleton();

  @override
  Widget build(BuildContext context) => Skeletonizer(
    child: ListView.separated(
      physics: const NeverScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(16, 4, 16, 0),
      itemCount: 4,
      separatorBuilder: (_, _) => const SizedBox(height: 10),
      itemBuilder: (_, _) => const AvailableMachineCard(machine: _placeholder, onAdd: null),
    ),
  );
}
