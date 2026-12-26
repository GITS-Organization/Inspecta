import 'package:flutter/material.dart';
import 'package:skeletonizer/skeletonizer.dart';

import '../../../../core/consts/app_colors.dart';
import '../../../../core/consts/app_text_styles.dart';
import '../../../../core/shared/m_search_field.dart';
import '../../../../core/widgets/empty_widget.dart';
import '../../../../l10n/app_localizations.dart';
import '../../../clients/domain/entities/client.dart';

/// The client's registered machines that are not in the job yet, searchable by
/// name, serial number and model. "Add" on one puts it in the job.
class AvailableMachinesList extends StatefulWidget {
  final List<ClientMachine> machines;

  /// The machine being added: its button spins, and no other can be pressed.
  final String? addingId;
  final bool enabled;
  final ValueChanged<ClientMachine> onAdd;

  const AvailableMachinesList({
    super.key,
    required this.machines,
    required this.onAdd,
    this.addingId,
    this.enabled = true,
  });

  @override
  State<AvailableMachinesList> createState() => _AvailableMachinesListState();
}

class _AvailableMachinesListState extends State<AvailableMachinesList> {
  final _search = TextEditingController();

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  List<ClientMachine> get _visible {
    final query = _search.text.trim().toLowerCase();
    if (query.isEmpty) return widget.machines;
    return [
      for (final machine in widget.machines)
        if ([machine.name, machine.serialNumber, machine.model].any((text) => text?.toLowerCase().contains(query) ?? false))
          machine,
    ];
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    if (widget.machines.isEmpty) {
      return EmptyState(title: t.availableMachinesEmptyTitle, message: t.availableMachinesEmptyMessage);
    }
    final visible = _visible;

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 4, 16, 12),
          child: ISearchField(
            controller: _search,
            hintText: t.availableMachinesSearchHint,
            onChanged: (_) => setState(() {}),
          ),
        ),
        Expanded(
          child: visible.isEmpty
              ? EmptyState(kind: EmptyKind.search, title: t.availableMachinesNoMatch)
              : ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
                  itemCount: visible.length,
                  separatorBuilder: (_, _) => const SizedBox(height: 10),
                  itemBuilder: (context, index) {
                    final machine = visible[index];
                    return AvailableMachineCard(
                      machine: machine,
                      adding: machine.id == widget.addingId,
                      onAdd: widget.enabled ? () => widget.onAdd(machine) : null,
                    );
                  },
                ),
        ),
      ],
    );
  }
}

/// One registered machine: its name, what identifies it, and "Add".
class AvailableMachineCard extends StatelessWidget {
  final ClientMachine machine;
  final bool adding;
  final VoidCallback? onAdd;

  const AvailableMachineCard({super.key, required this.machine, required this.onAdd, this.adding = false});

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final serial = machine.serialNumber?.trim() ?? '';
    final facts = [
      machine.capacity,
      machine.manufacturer,
      machine.model,
    ].whereType<String>().map((part) => part.trim()).where((part) => part.isNotEmpty).join(' · ');

    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: Colors.white,
        borderRadius: BorderRadius.circular(18),
        border: Border.all(color: AppColours.borderSubtle),
      ),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(machine.name, style: AppTextStyles.cardTitle.copyWith(fontSize: 16)),
                if (serial.isNotEmpty) Text(t.machineSerialTag(serial), style: AppTextStyles.caption),
                if (facts.isNotEmpty) Text(facts, style: AppTextStyles.caption),
              ],
            ),
          ),
          const SizedBox(width: 10),
          Skeleton.leaf(
            child: OutlinedButton(
              onPressed: adding ? null : onAdd,
              style: OutlinedButton.styleFrom(
                minimumSize: const Size(72, 44),
                foregroundColor: AppColours.primaryColor,
                side: const BorderSide(color: AppColours.border),
              ),
              child: adding
                  ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2.5))
                  : Text(t.addMachineChooseAction),
            ),
          ),
        ],
      ),
    );
  }
}
