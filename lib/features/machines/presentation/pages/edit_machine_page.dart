import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_bloc/flutter_bloc.dart';

import '../../../../core/consts/app_colors.dart';
import '../../../../core/framework/mtoast.dart';
import '../../../../core/shared/m_notice.dart';
import '../../../../core/widgets/banner_art.dart';
import '../../../../injection.dart';
import '../../../../l10n/app_localizations.dart';
import '../../../requests/domain/entities/requests_failure.dart';
import '../../domain/entities/job_machines.dart';
import '../../domain/entities/machine_change_failure.dart';
import '../../domain/entities/machine_details.dart';
import '../../domain/usecases/get_machine_types.dart';
import '../bloc/job_machines_cubit.dart';
import '../bloc/machine_details_cubit.dart';
import '../widgets/machine_change_labels.dart';
import '../widgets/machine_details_form.dart';
import '../widgets/machine_widgets.dart';

/// Corrects the details of a machine of the job. Open it with [open].
class EditMachinePage extends StatefulWidget {
  final MachineSummary machine;

  const EditMachinePage({super.key, required this.machine});

  /// [jobMachines] is the cubit of the list the machine is in.
  static Future<void> open(
    BuildContext context, {
    required JobMachinesCubit jobMachines,
    required MachineSummary machine,
  }) => Navigator.of(context).push(
    MaterialPageRoute<void>(
      builder: (_) => MultiBlocProvider(
        providers: [
          BlocProvider.value(value: jobMachines),
          BlocProvider(
            create: (_) => getIt<MachineDetailsCubit>(param1: jobMachines.requestId, param2: machine)..load(),
          ),
        ],
        child: EditMachinePage(machine: machine),
      ),
    ),
  );

  @override
  State<EditMachinePage> createState() => _EditMachinePageState();
}

class _EditMachinePageState extends State<EditMachinePage> {
  /// Goes back to the list, unless the inspector already did while the details
  /// were being sent.
  void _leave() {
    if (mounted && (ModalRoute.of(context)?.isCurrent ?? false)) Navigator.of(context).pop();
  }

  Future<void> _save(MachineDetails details) async {
    final t = AppLocalizations.of(context)!;
    final outcome = await context.read<JobMachinesCubit>().editDetails(widget.machine.requestItemId, details);
    final failure = outcome.failure;
    if (outcome.done) {
      MToast.showSuccess(message: t.machineDetailsSaved);
      _leave();
    } else if (failure != null) {
      MToast.showError(message: failure.text(t));
      // It can't be corrected any more: the list, read again, shows why.
      final over =
          failure.code == MachineChangeFailureCode.jobNotOpen ||
          failure.code == MachineChangeFailureCode.conflict ||
          failure.code == MachineChangeFailureCode.certificateLocked;
      if (over) _leave();
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.dark,
      child: Scaffold(
        backgroundColor: AppColours.background,
        body: Column(
          children: [
            MachinesHeader(
              eyebrow: widget.machine.name,
              title: t.editDetailsAction,
              style: AppBannerStyle.ringsCompact,
            ),
            const SizedBox(height: 12),
            Expanded(
              child: BlocBuilder<MachineDetailsCubit, MachineDetailsState>(
                builder: (context, state) {
                  final failure = state.failure;
                  if (failure != null) {
                    return Padding(
                      padding: const EdgeInsets.all(24),
                      child: Column(
                        children: [
                          MNotice(
                            type: MNoticeType.error,
                            message: failure == RequestsFailureCode.network ? t.errorNetwork : t.machineDetailsLoadError,
                          ),
                          const SizedBox(height: 16),
                          OutlinedButton(onPressed: context.read<MachineDetailsCubit>().load, child: Text(t.retry)),
                        ],
                      ),
                    );
                  }
                  final loaded = state.details;
                  if (loaded == null) {
                    return const Center(child: CircularProgressIndicator(color: AppColours.primaryColor));
                  }
                  return BlocBuilder<JobMachinesCubit, JobMachinesState>(
                    builder: (context, job) => MachineDetailsForm(
                      initial: loaded.details,
                      initialIsGear: widget.machine.isGear,
                      locationKnown: loaded.locationKnown,
                      loadTypes: getIt<GetMachineTypes>().call,
                      submitLabel: t.saveDetailsAction,
                      sending: job.isChanging,
                      onSubmit: _save,
                    ),
                  );
                },
              ),
            ),
          ],
        ),
      ),
    );
  }
}
