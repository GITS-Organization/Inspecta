import 'package:equatable/equatable.dart';

/// What the inspector types about a machine: a new one found on site, or the
/// corrected details of one already in the job. A null part is "not given".
class MachineDetails extends Equatable {
  /// The machine's type, as the catalogue names it.
  final String name;

  /// Null on a new machine that is not a gear: it is one machine.
  final int? quantity;
  final String? serialNumber;

  /// The safe working load (SWL).
  final String? capacity;
  final String? manufacturer;
  final String? model;
  final String? location;

  /// Not on the screen, but part of the details: sent back as they were read,
  /// since the API clears what a correction leaves out.
  final String? type;
  final String? issueDescription;

  const MachineDetails({
    required this.name,
    this.quantity,
    this.serialNumber,
    this.capacity,
    this.manufacturer,
    this.model,
    this.location,
    this.type,
    this.issueDescription,
  });

  static final _digit = RegExp(r'\p{Nd}', unicode: true);

  /// The API takes a text without a digit ("N/A", "-") for no serial number at
  /// all, and then can't tell two machines apart.
  static bool isSerialNumber(String text) => _digit.hasMatch(text);

  @override
  List<Object?> get props => [
    name,
    quantity,
    serialNumber,
    capacity,
    manufacturer,
    model,
    location,
    type,
    issueDescription,
  ];
}

/// The details of a machine of the job, read for correcting them.
class EditableMachineDetails extends Equatable {
  final MachineDetails details;

  /// False when the saved location could not be read: saving would then clear
  /// one the inspector was never shown, so the screen says so.
  final bool locationKnown;

  const EditableMachineDetails(this.details, {this.locationKnown = true});

  @override
  List<Object?> get props => [details, locationKnown];
}
