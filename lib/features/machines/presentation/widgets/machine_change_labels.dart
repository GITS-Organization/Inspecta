import '../../../../l10n/app_localizations.dart';
import '../../domain/entities/machine_change_failure.dart';

extension MachineChangeFailureText on MachineChangeFailure {
  /// The API's own explanation when it gave one. `conflict` is worded here: the
  /// API uses it for any clash, and on this screen it means one thing.
  String text(AppLocalizations t) => switch (code) {
    MachineChangeFailureCode.conflict => t.machineAlreadyInJob,
    _ when detail != null => detail!,
    MachineChangeFailureCode.alreadyInJob => t.machineAlreadyInJob,
    MachineChangeFailureCode.network => t.machineChangeNoAnswer,
    MachineChangeFailureCode.permissionDenied => t.machineChangeForbidden,
    _ => t.actionFailed,
  };
}
