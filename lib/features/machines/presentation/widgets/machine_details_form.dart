import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../../core/consts/app_colors.dart';
import '../../../../core/consts/app_text_styles.dart';
import '../../../../core/shared/m_card.dart';
import '../../../../core/shared/m_notice.dart';
import '../../../../core/shared/m_primary_button.dart';
import '../../../../core/shared/m_text_field.dart';
import '../../../../core/widgets/picker_sheet.dart';
import '../../../../l10n/app_localizations.dart';
import '../../domain/entities/machine_details.dart';
import '../../domain/entities/machine_type.dart';

/// The details of a machine, typed on site: a new one, or ([initial]) one of
/// the job being corrected.
///
/// The type is picked from the catalogue, never typed. A machine is told apart
/// by its serial number, so that is asked for unless the inspector says there
/// is none; a gear is counted, so it has a quantity instead.
class MachineDetailsForm extends StatefulWidget {
  static const maxQuantity = 10000;

  final MachineDetails? initial;

  /// Whether [initial] is a gear.
  final bool initialIsGear;

  /// False when the saved location could not be read: the form says that
  /// leaving it empty clears it.
  final bool locationKnown;
  final Future<List<MachineType>> Function() loadTypes;
  final String submitLabel;

  /// The details are being sent: the button spins and ignores taps.
  final bool sending;
  final ValueChanged<MachineDetails> onSubmit;

  const MachineDetailsForm({
    super.key,
    required this.loadTypes,
    required this.submitLabel,
    required this.sending,
    required this.onSubmit,
    this.initial,
    this.initialIsGear = false,
    this.locationKnown = true,
  });

  @override
  State<MachineDetailsForm> createState() => _MachineDetailsFormState();
}

class _MachineDetailsFormState extends State<MachineDetailsForm> {
  // The API's limits.
  static const _maxText = 200;
  static const _maxSerial = 600;
  static const _maxLocation = 500;

  late final _initial = widget.initial;
  late String? _name = _initial?.name;
  late bool _isGear = widget.initialIsGear;
  bool _noSerial = false;

  /// Errors show once the inspector has tried to send the form.
  bool _submitted = false;

  late final _serial = TextEditingController(text: widget.initialIsGear ? null : _initial?.serialNumber);
  late final _quantity = TextEditingController(
    text: widget.initialIsGear ? _initial?.quantity?.toString() : null,
  );
  late final _capacity = TextEditingController(text: _initial?.capacity);
  late final _manufacturer = TextEditingController(text: _initial?.manufacturer);
  late final _model = TextEditingController(text: _initial?.model);
  late final _location = TextEditingController(text: _initial?.location);

  @override
  void dispose() {
    for (final controller in [_serial, _quantity, _capacity, _manufacturer, _model, _location]) {
      controller.dispose();
    }
    super.dispose();
  }

  Future<void> _pickType() async {
    final t = AppLocalizations.of(context)!;
    final type = await PickerSheet.show<MachineType>(
      context,
      title: t.machineTypeLabel,
      searchHint: t.machineTypeSearchHint,
      emptyText: t.machineTypeNoMatch,
      load: widget.loadTypes,
      titleOf: (type) => type.name,
      subtitleOf: (type) => type.aliases.join(' · '),
      matches: (type, query) => type.matches(query),
    );
    if (type == null || !mounted) return;
    setState(() {
      _name = type.name;
      _isGear = type.isGear;
    });
  }

  static String? _given(TextEditingController controller) {
    final text = controller.text.trim();
    return text.isEmpty ? null : text;
  }

  /// The quantity typed, or null when it isn't one the API takes. An Arabic
  /// keyboard types its own digits.
  int? get _quantityValue {
    final digits = String.fromCharCodes([
      for (final rune in _quantity.text.trim().runes) rune >= 0x660 && rune <= 0x669 ? rune - 0x660 + 0x30 : rune,
    ]);
    final value = int.tryParse(digits);
    return value != null && value >= 1 && value <= MachineDetailsForm.maxQuantity ? value : null;
  }

  String? _serialError(AppLocalizations t) {
    if (_isGear || _noSerial) return null;
    final serial = _given(_serial);
    if (serial == null) return t.machineSerialRequired;
    return MachineDetails.isSerialNumber(serial) ? null : t.machineSerialNoDigit;
  }

  String? _quantityError(AppLocalizations t) =>
      _isGear && _quantityValue == null ? t.machineQuantityInvalid(MachineDetailsForm.maxQuantity) : null;

  /// What a gear already had for serial numbers belongs to its certificate: it
  /// is not on this form, only sent back.
  String? get _serialToSend {
    if (_isGear) return widget.initialIsGear ? _initial?.serialNumber : null;
    return _noSerial ? null : _given(_serial);
  }

  int? get _quantityToSend {
    if (_isGear) return _quantityValue;
    // A new machine is one machine; a corrected one keeps the count it has.
    return _initial == null || widget.initialIsGear ? null : _initial.quantity;
  }

  void _submit() {
    if (widget.sending) return;
    final t = AppLocalizations.of(context)!;
    final name = _name;
    setState(() => _submitted = true);
    if (name == null || _serialError(t) != null || _quantityError(t) != null) return;
    FocusManager.instance.primaryFocus?.unfocus();
    widget.onSubmit(
      MachineDetails(
        name: name,
        quantity: _quantityToSend,
        serialNumber: _serialToSend,
        capacity: _given(_capacity),
        manufacturer: _given(_manufacturer),
        model: _given(_model),
        location: _given(_location),
        // Another type of machine: what was written about the old one's type no
        // longer holds.
        type: name == _initial?.name ? _initial?.type : null,
        issueDescription: _initial?.issueDescription,
      ),
    );
  }

  Widget _optional(AppLocalizations t, String label, TextEditingController controller, {int max = _maxText}) =>
      MTextField(
        controller: controller,
        label: t.optionalFieldLabel(label),
        textInputAction: TextInputAction.next,
        inputFormatters: [LengthLimitingTextInputFormatter(max)],
      );

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    const gap = SizedBox(height: 16);

    return Column(
      children: [
        Expanded(
          child: ListView(
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
            children: [
              MCard(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    _TypeField(
                      value: _name,
                      errorText: _submitted && _name == null ? t.machineTypeRequired : null,
                      onTap: widget.sending ? null : _pickType,
                    ),
                    if (_name != null) ...[
                      gap,
                      if (_isGear) ...[
                        MTextField(
                          key: const ValueKey('quantity'),
                          controller: _quantity,
                          label: t.quantityLabel,
                          keyboardType: TextInputType.number,
                          textInputAction: TextInputAction.next,
                          inputFormatters: [
                            FilteringTextInputFormatter.allow(RegExp('[0-9٠-٩]')),
                            LengthLimitingTextInputFormatter(5),
                          ],
                          errorText: _submitted ? _quantityError(t) : null,
                          onChanged: (_) => setState(() {}),
                        ),
                        const SizedBox(height: 6),
                        Text(t.machineGearHint, style: AppTextStyles.caption),
                      ] else ...[
                        MTextField(
                          key: const ValueKey('serial'),
                          controller: _serial,
                          enabled: !_noSerial,
                          label: t.machineSerialNumberLabel,
                          textInputAction: TextInputAction.next,
                          inputFormatters: [LengthLimitingTextInputFormatter(_maxSerial)],
                          errorText: _submitted ? _serialError(t) : null,
                          onChanged: (_) => setState(() {}),
                        ),
                        // The card's own colour would hide the row's ink.
                        Material(
                          type: MaterialType.transparency,
                          child: CheckboxListTile(
                            value: _noSerial,
                            onChanged: (value) => setState(() => _noSerial = value ?? false),
                            title: Text(t.machineNoSerialCheck, style: AppTextStyles.subtitle),
                            controlAffinity: ListTileControlAffinity.leading,
                            contentPadding: EdgeInsets.zero,
                            activeColor: AppColours.primaryColor,
                          ),
                        ),
                      ],
                      gap,
                      _optional(t, t.machineSwlLabel, _capacity),
                      gap,
                      _optional(t, t.manufacturerLabel, _manufacturer),
                      gap,
                      _optional(t, t.machineModelLabel, _model),
                      gap,
                      _optional(t, t.locationLabel, _location, max: _maxLocation),
                      if (!widget.locationKnown) ...[
                        const SizedBox(height: 8),
                        MNotice(type: MNoticeType.info, message: t.machineLocationUnknown),
                      ],
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
        Container(
          padding: const EdgeInsets.fromLTRB(20, 16, 20, 16),
          decoration: const BoxDecoration(
            color: Colors.white,
            border: Border(top: BorderSide(color: AppColours.borderSubtle)),
          ),
          child: SafeArea(
            top: false,
            child: MPrimaryButton(label: widget.submitLabel, loading: widget.sending, onPressed: _submit),
          ),
        ),
      ],
    );
  }
}

/// The type as a box that opens the list of types; it can't be typed in.
class _TypeField extends StatelessWidget {
  final String? value;
  final String? errorText;
  final VoidCallback? onTap;

  const _TypeField({required this.value, required this.errorText, required this.onTap});

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final radius = BorderRadius.circular(14);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(t.machineTypeLabel, style: AppTextStyles.fieldLabel),
        const SizedBox(height: 8),
        Semantics(
          button: true,
          child: Material(
            color: Colors.white,
            borderRadius: radius,
            child: InkWell(
              borderRadius: radius,
              onTap: onTap,
              child: Container(
                constraints: const BoxConstraints(minHeight: MTextField.height),
                padding: const EdgeInsetsDirectional.only(start: 14, end: 8),
                decoration: BoxDecoration(
                  borderRadius: radius,
                  border: Border.all(color: errorText == null ? AppColours.border : AppColours.errorIcon),
                ),
                child: Row(
                  children: [
                    Expanded(
                      child: Text(
                        value ?? t.machineTypeHint,
                        style: AppTextStyles.input.copyWith(
                          color: value == null ? AppColours.inkMuted : null,
                          fontWeight: value == null ? FontWeight.w400 : null,
                        ),
                      ),
                    ),
                    const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppColours.inkMuted),
                  ],
                ),
              ),
            ),
          ),
        ),
        if (errorText != null) ...[
          const SizedBox(height: 6),
          Semantics(
            liveRegion: true,
            child: Text(
              errorText!,
              style: AppTextStyles.caption.copyWith(color: AppColours.errorIcon, fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ],
    );
  }
}
