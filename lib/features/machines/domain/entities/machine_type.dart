import 'package:equatable/equatable.dart';

/// One kind of machine the catalogue knows ("Forklift Truck", "Eye Bolt"). A
/// new machine is always one of these: its [name] is sent back exactly as the
/// API wrote it.
class MachineType extends Equatable {
  final String name;

  /// Other names the same kind goes by, for the search.
  final List<String> aliases;

  /// A gear is inspected in numbers: it has a quantity, and its serial numbers
  /// are typed in its certificate.
  final bool isGear;

  const MachineType({required this.name, this.aliases = const [], this.isGear = false});

  /// Whether the kind's name or one of its aliases holds [query] (lower-cased).
  bool matches(String query) =>
      name.toLowerCase().contains(query) || aliases.any((alias) => alias.toLowerCase().contains(query));

  @override
  List<Object?> get props => [name, aliases, isGear];
}
