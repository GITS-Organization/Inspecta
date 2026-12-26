import '../../domain/entities/machine_details.dart';
import '../../domain/entities/machine_form.dart';

String? _given(String? text) {
  final trimmed = text?.trim() ?? '';
  return trimmed.isEmpty ? null : trimmed;
}

/// The body of `POST /quotation-queue/{id}/machines` for a new machine: what
/// was not given is left out.
class NewMachineBody {
  final MachineDetails details;

  const NewMachineBody(this.details);

  Map<String, dynamic> toJson() => {
    // The type's name exactly as the catalogue wrote it, so not trimmed.
    'name': details.name,
    'quantity': ?details.quantity,
    'serialNumber': ?_given(details.serialNumber),
    'capacity': ?_given(details.capacity),
    'manufacturer': ?_given(details.manufacturer),
    'model': ?_given(details.model),
    'location': ?_given(details.location),
  };
}

/// The body of `PUT /quotation-queue/{id}/machines/{itemId}/details`: every
/// field, each time, since the API clears one that is left out. An empty one is
/// sent as null.
class EditMachineBody {
  final MachineDetails details;

  const EditMachineBody(this.details);

  Map<String, dynamic> toJson() => {
    'name': details.name,
    'quantity': details.quantity ?? 1,
    'type': _given(details.type),
    'serialNumber': _given(details.serialNumber),
    'capacity': _given(details.capacity),
    'manufacturer': _given(details.manufacturer),
    'model': _given(details.model),
    'location': _given(details.location),
    'issueDescription': _given(details.issueDescription),
  };
}

/// The body of `PUT /quotation-queue/{id}/machines/{itemId}`: only what
/// changed; parts left empty are left out.
class SaveMachineBody {
  final MachineFormChanges changes;

  const SaveMachineBody(this.changes);

  Map<String, dynamic> toJson() => {
    if (changes.fields.isNotEmpty) 'fields': changes.fields,
    if (changes.checklist.isNotEmpty)
      'checklist': {
        for (final entry in changes.checklist.entries)
          entry.key: {
            'value': entry.value.value,
            if (entry.value.note != null) 'note': entry.value.note,
          },
      },
    if (changes.answers.isNotEmpty) 'answers': changes.answers,
    if (changes.result != null) 'result': changes.result,
    if (changes.texts.isNotEmpty) 'texts': changes.texts,
    if (changes.dates.isNotEmpty) 'dates': changes.dates,
  };
}
