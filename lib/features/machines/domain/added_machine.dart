import 'entities/job_machines.dart';

/// Finds the machine that was just added in [after], the list the API answered
/// with. The answer doesn't say which one it is, so it is the one whose id was
/// not in the job before ([before], the ids held when the request was sent).
///
/// There can be more than one new id: the coordinator may have added a machine
/// since the list was last read. What was sent then tells them apart — the
/// serial number first, then the name, then the quantity. Null when it still
/// isn't certain: opening the wrong machine's certificate would be worse than
/// staying on the list.
MachineSummary? findAddedMachine({
  required Set<String> before,
  required List<MachineSummary> after,
  required String name,
  String? serialNumber,
  int? quantity,
}) {
  var candidates = [
    for (final machine in after)
      if (machine.requestItemId.isNotEmpty && !before.contains(machine.requestItemId)) machine,
  ];
  if (candidates.length == 1) return candidates.single;

  final serial = _normal(serialNumber);
  final tests = <bool Function(MachineSummary)>[
    // Without a serial number, ours is one that has none either.
    (machine) => _normal(machine.serialNumber) == serial,
    (machine) => _normal(machine.name) == _normal(name),
    if (quantity != null) (machine) => machine.quantity == quantity,
  ];
  for (final test in tests) {
    final matching = candidates.where(test).toList();
    if (matching.length == 1) return matching.single;
    // A test nothing passes says nothing: the API may write the value its own
    // way.
    if (matching.isNotEmpty) candidates = matching;
  }
  return null;
}

String _normal(String? text) => (text ?? '').trim().toLowerCase();
