import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:inspecta/features/clients/domain/entities/client.dart';
import 'package:inspecta/features/machines/data/datasources/machines_api_client_services.dart';
import 'package:inspecta/features/machines/data/repositories/machines_repository_impl.dart';
import 'package:inspecta/features/machines/domain/added_machine.dart';
import 'package:inspecta/features/machines/domain/entities/job_machines.dart';
import 'package:inspecta/features/machines/domain/entities/machine_change_failure.dart';
import 'package:inspecta/features/machines/domain/entities/machine_details.dart';
import 'package:inspecta/features/machines/domain/entities/machine_status.dart';
import 'package:inspecta/features/machines/domain/entities/machine_type.dart';
import 'package:inspecta/features/machines/domain/repositories/machines_repository.dart';
import 'package:inspecta/features/machines/domain/usecases/add_job_machine.dart';
import 'package:inspecta/features/machines/domain/usecases/edit_machine_details.dart';
import 'package:inspecta/features/machines/domain/usecases/get_job_machines.dart';
import 'package:inspecta/features/machines/domain/usecases/get_machine_types.dart';
import 'package:inspecta/features/machines/domain/usecases/remove_job_machine.dart';
import 'package:inspecta/features/machines/domain/usecases/start_job_inspection.dart';
import 'package:inspecta/features/machines/domain/usecases/submit_all_machines.dart';
import 'package:inspecta/features/machines/presentation/bloc/job_machines_cubit.dart';
import 'package:inspecta/features/requests/domain/entities/requests_failure.dart';

/// Answers every request with [status] and [answer], and keeps what was sent:
/// the real API client runs, so the paths and methods are checked too.
class _Server implements HttpClientAdapter {
  int status = 200;
  Object? answer;
  bool offline = false;
  final sent = <({String method, String path, Object? body})>[];

  @override
  Future<ResponseBody> fetch(RequestOptions options, Stream<Uint8List>? body, Future<void>? cancel) async {
    final bytes = body == null ? <int>[] : (await body.toList()).expand((chunk) => chunk).toList();
    sent.add((
      method: options.method,
      path: options.uri.path,
      body: bytes.isEmpty ? null : jsonDecode(utf8.decode(bytes)),
    ));
    if (offline) throw DioException.connectionError(requestOptions: options, reason: 'offline');
    return ResponseBody.fromString(
      jsonEncode(answer),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

(_Server, MachinesRepositoryImpl) _repository() {
  final server = _Server()
    ..answer = {
      'requestId': 'job-1',
      'requestStatus': 'in_progress',
      'machines': [
        {'requestItemId': 'm1', 'name': 'Forklift Truck', 'quantity': 1, 'status': 'not_started', 'canEdit': true},
      ],
    };
  final dio = Dio(BaseOptions(baseUrl: 'https://test.invalid/api/v1/', contentType: Headers.jsonContentType))
    ..httpClientAdapter = server;
  return (server, MachinesRepositoryImpl(MachinesApiClientServices(dio)));
}

MachineSummary _machine(String id, {String name = 'Forklift Truck', String? serial, int quantity = 1}) =>
    MachineSummary(
      requestItemId: id,
      name: name,
      quantity: quantity,
      serialNumber: serial,
      status: MachineStatus.notStarted,
      canEdit: true,
    );

JobMachines _job(List<MachineSummary> machines) => JobMachines(
  requestId: 'job-1',
  requestStatus: 'in_progress',
  clientName: 'Al Noor',
  location: 'Cairo',
  progress: MachineProgress(total: machines.length),
  machines: machines,
);

class _Repo extends Fake implements MachinesRepository {
  JobMachines current = _job([_machine('m1')]);
  int loads = 0;
  int posts = 0;
  int typeReads = 0;

  /// What the next change answers with, or throws.
  Future<JobMachines> Function() change = () async => throw StateError('no answer set');
  Future<JobMachines> Function()? load;
  Future<List<MachineType>> Function() types = () async => const [];

  @override
  Future<JobMachines> getMachines(String requestId) {
    loads++;
    return load?.call() ?? Future.value(current);
  }

  @override
  Future<JobMachines> addRegisteredMachine(String requestId, String equipmentId) {
    posts++;
    return change();
  }

  @override
  Future<JobMachines> addNewMachine(String requestId, MachineDetails details) {
    posts++;
    return change();
  }

  @override
  Future<JobMachines> editMachineDetails(String requestId, String requestItemId, MachineDetails details) => change();

  @override
  Future<JobMachines> removeMachine(String requestId, String requestItemId) => change();

  @override
  Future<List<MachineType>> getMachineTypes() {
    typeReads++;
    return types();
  }
}

JobMachinesCubit _cubit(_Repo repo) => JobMachinesCubit(
  requestId: 'job-1',
  getMachines: GetJobMachines(repo),
  startInspection: StartJobInspection(repo),
  submitAll: SubmitAllMachines(repo),
  addMachine: AddJobMachine(repo),
  editDetails: EditMachineDetails(repo),
  removeMachine: RemoveJobMachine(repo),
);

void main() {
  const machines = '/api/v1/quotation-queue/job-1/machines';

  group('what is sent', () {
    test('a registered machine: only its equipmentId', () async {
      final (server, repo) = _repository();
      final job = await repo.addRegisteredMachine('job-1', 'eq-7');

      expect(server.sent.single.method, 'POST');
      expect(server.sent.single.path, machines);
      expect(server.sent.single.body, {'equipmentId': 'eq-7'});
      expect(job.machines.single.requestItemId, 'm1');
    });

    test('a new machine: its details, without what was not given', () async {
      final (server, repo) = _repository();
      await repo.addNewMachine(
        'job-1',
        const MachineDetails(name: 'Forklift Truck', serialNumber: ' FK-100 ', capacity: '3 ton', model: '  '),
      );

      expect(server.sent.single.body, {'name': 'Forklift Truck', 'serialNumber': 'FK-100', 'capacity': '3 ton'});
    });

    test('a gear: its quantity', () async {
      final (server, repo) = _repository();
      await repo.addNewMachine('job-1', const MachineDetails(name: 'Eye Bolt', quantity: 12));

      expect(server.sent.single.body, {'name': 'Eye Bolt', 'quantity': 12});
    });

    test('a correction: every field, the empty ones as null', () async {
      final (server, repo) = _repository();
      await repo.editMachineDetails(
        'job-1',
        'm1',
        const MachineDetails(name: 'Forklift Truck', quantity: 2, serialNumber: 'FK-101', location: 'Hall 2'),
      );

      expect(server.sent.single.method, 'PUT');
      expect(server.sent.single.path, '$machines/m1/details');
      expect(server.sent.single.body, {
        'name': 'Forklift Truck',
        'quantity': 2,
        'type': null,
        'serialNumber': 'FK-101',
        'capacity': null,
        'manufacturer': null,
        'model': null,
        'location': 'Hall 2',
        'issueDescription': null,
      });
    });

    test('a removal', () async {
      final (server, repo) = _repository();
      await repo.removeMachine('job-1', 'm1');

      expect(server.sent.single.method, 'DELETE');
      expect(server.sent.single.path, '$machines/m1');
    });
  });

  group('what is read', () {
    test("the client's machines that are not in the job", () async {
      final (server, repo) = _repository();
      server.answer = [
        {'id': 'eq-1', 'name': 'Scissor Lift', 'serialNumber': 'SL-1', 'model': 'GS', 'capacity': '1 t'},
        {'name': 'without an id'},
      ];

      expect(await repo.getAvailableMachines('job-1'), const [
        ClientMachine(id: 'eq-1', name: 'Scissor Lift', serialNumber: 'SL-1', model: 'GS', capacity: '1 t'),
      ]);
      expect(server.sent.single.path, '/api/v1/quotation-queue/job-1/available-machines');
    });

    test('the machine types, found by an alias too', () async {
      final (server, repo) = _repository();
      server.answer = [
        {
          'name': 'Eye Bolt',
          'aliases': ['Lifting Eye'],
          'isGear': true,
        },
      ];

      final type = (await repo.getMachineTypes()).single;
      expect(server.sent.single.path, '/api/v1/certifications/machine-types');
      expect(type.isGear, isTrue);
      expect(type.matches('lifting'), isTrue);
      expect(type.matches('crane'), isFalse);
    });

    test('the types are read once for the session; a failed read is not kept', () async {
      final repo = _Repo()..types = () async => throw const RequestsFailure(RequestsFailureCode.network);
      final getTypes = GetMachineTypes(repo);
      await expectLater(getTypes(), throwsA(isA<RequestsFailure>()));

      repo.types = () async => const [MachineType(name: 'Eye Bolt', isGear: true)];
      expect(await getTypes(), hasLength(1));
      expect(await getTypes(), hasLength(1));
      expect(repo.typeReads, 2);
    });

    test('the details to correct take what the list leaves out from the request', () async {
      final (server, repo) = _repository();
      server.answer = {
        'items': [
          {'id': 'other', 'location': 'Elsewhere'},
          {'id': 'm1', 'type': 'Truck', 'location': 'Hall 2', 'issueDescription': 'Leaking'},
        ],
      };

      final loaded = await repo.getMachineDetails('job-1', _machine('m1', serial: 'FK-1', quantity: 3));

      expect(server.sent.single.path, '/api/v1/requests/job-1');
      expect(loaded.locationKnown, isTrue);
      expect(
        loaded.details,
        const MachineDetails(
          name: 'Forklift Truck',
          quantity: 3,
          serialNumber: 'FK-1',
          type: 'Truck',
          location: 'Hall 2',
          issueDescription: 'Leaking',
        ),
      );
    });

    test('a request that may not be read leaves the location unknown; no connection is an error', () async {
      final (server, repo) = _repository();
      server.status = 403;
      expect((await repo.getMachineDetails('job-1', _machine('m1'))).locationKnown, isFalse);

      server.offline = true;
      await expectLater(repo.getMachineDetails('job-1', _machine('m1')), throwsA(isA<RequestsFailure>()));
    });
  });

  group('refusals', () {
    for (final (status, code, expected) in const [
      (400, 'bad_request', MachineChangeFailureCode.badRequest),
      (409, 'machine_already_in_job', MachineChangeFailureCode.alreadyInJob),
      (409, 'certificate_locked', MachineChangeFailureCode.certificateLocked),
      (409, 'machine_already_started', MachineChangeFailureCode.alreadyStarted),
      (409, 'job_not_open', MachineChangeFailureCode.jobNotOpen),
      (409, 'conflict', MachineChangeFailureCode.conflict),
      (409, 'something_new', MachineChangeFailureCode.refused),
      (403, 'forbidden', MachineChangeFailureCode.permissionDenied),
      (500, null, MachineChangeFailureCode.unknown),
    ]) {
      test('$status $code carries its detail', () async {
        final (server, repo) = _repository();
        server
          ..status = status
          ..answer = {'code': code, 'detail': 'Why not.', 'status': status};

        await expectLater(
          repo.removeMachine('job-1', 'm1'),
          throwsA(
            isA<MachineChangeFailure>()
                .having((f) => f.code, 'code', expected)
                .having((f) => f.detail, 'detail', 'Why not.'),
          ),
        );
      });
    }

    test('no connection', () async {
      final (server, repo) = _repository();
      server.offline = true;
      await expectLater(
        repo.addRegisteredMachine('job-1', 'eq-1'),
        throwsA(isA<MachineChangeFailure>().having((f) => f.code, 'code', MachineChangeFailureCode.network)),
      );
    });
  });

  group('finding the added machine', () {
    MachineSummary? find(List<MachineSummary> after, {String name = 'Forklift Truck', String? serial, int? quantity}) =>
        findAddedMachine(before: {'m1'}, after: after, name: name, serialNumber: serial, quantity: quantity);

    test('is the one whose id was not there before, wherever it is in the list', () {
      expect(find([_machine('m2'), _machine('m1')])?.requestItemId, 'm2');
    });

    test('is told apart by serial number, then name, then quantity when others were added meanwhile', () {
      final bySerial = [_machine('m1'), _machine('m2', serial: 'FK-1'), _machine('m3', serial: 'FK-2')];
      expect(find(bySerial, serial: 'fk-2 ')?.requestItemId, 'm3');

      final byName = [_machine('m2', name: 'Crane'), _machine('m3')];
      expect(find(byName)?.requestItemId, 'm3');

      final byQuantity = [_machine('m2', name: 'Eye Bolt', quantity: 4), _machine('m3', name: 'Eye Bolt', quantity: 12)];
      expect(find(byQuantity, name: 'Eye Bolt', quantity: 12)?.requestItemId, 'm3');
    });

    test('is none rather than a guess', () {
      expect(find([_machine('m2'), _machine('m3')]), isNull);
      expect(find([_machine('m1')]), isNull);
    });
  });

  group("the job's list", () {
    test('is replaced by the answer, which names the new machine', () async {
      final repo = _Repo();
      final cubit = _cubit(repo);
      await cubit.start();
      repo.change = () async => _job([_machine('m1'), _machine('m2', serial: 'FK-1')]);

      final outcome = await cubit.addNew(const MachineDetails(name: 'Forklift Truck', serialNumber: 'FK-1'));

      expect(outcome.done, isTrue);
      expect(outcome.added?.requestItemId, 'm2');
      expect(cubit.state.machines!.machines, hasLength(2));
      expect(cubit.state.isChanging, isFalse);
      expect(repo.loads, 1);
      await cubit.close();
    });

    test('a double tap adds once', () async {
      final repo = _Repo();
      final cubit = _cubit(repo);
      await cubit.start();
      final answer = Completer<JobMachines>();
      repo.change = () => answer.future;

      const machine = ClientMachine(id: 'eq-1', name: 'Forklift Truck');
      final first = cubit.addRegistered(machine);
      expect(cubit.state.changingId, 'eq-1');
      final second = await cubit.addRegistered(machine);
      answer.complete(_job([_machine('m1'), _machine('m2')]));

      expect(second.done, isFalse);
      expect(second.failure, isNull);
      expect((await first).added?.requestItemId, 'm2');
      expect(repo.posts, 1);
      await cubit.close();
    });

    test('a reload that was already on its way does not bring the old list back', () async {
      final repo = _Repo();
      final cubit = _cubit(repo);
      await cubit.start();
      final slow = Completer<JobMachines>();
      repo.load = () => slow.future;
      final reload = cubit.start();
      repo.change = () async => _job([_machine('m1'), _machine('m2')]);
      await cubit.addNew(const MachineDetails(name: 'Forklift Truck'));
      slow.complete(_job([_machine('m1')]));
      await reload;

      expect(cubit.state.machines!.machines, hasLength(2));
      await cubit.close();
    });

    for (final (code, reloads) in const [
      (MachineChangeFailureCode.jobNotOpen, true),
      (MachineChangeFailureCode.conflict, true),
      (MachineChangeFailureCode.network, true),
      (MachineChangeFailureCode.badRequest, false),
      (MachineChangeFailureCode.permissionDenied, false),
    ]) {
      test('after ${code.name} it is ${reloads ? 'read again' : 'left as it is'}', () async {
        final repo = _Repo();
        final cubit = _cubit(repo);
        await cubit.start();
        repo
          ..change = (() async => throw MachineChangeFailure(code, detail: 'Why not.'))
          ..current = _job(const []);

        final outcome = await cubit.remove('m1');
        await pumpEventQueue();

        expect(outcome.failure?.code, code);
        expect(cubit.state.isChanging, isFalse);
        expect(repo.loads, reloads ? 2 : 1);
        expect(cubit.state.machines!.machines, hasLength(reloads ? 0 : 1));
        await cubit.close();
      });
    }
  });
}
