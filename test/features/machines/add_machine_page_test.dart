import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:inspecta/core/enums/job_status.dart';
import 'package:inspecta/core/framework/mtoast.dart';
import 'package:inspecta/features/auth/domain/entities/user.dart';
import 'package:inspecta/features/auth/domain/entities/user_role.dart';
import 'package:inspecta/features/auth/presentation/bloc/auth_cubit.dart';
import 'package:inspecta/features/certificate/domain/machine_certificate_source.dart';
import 'package:inspecta/features/certificate/presentation/bloc/certificate_cubit.dart';
import 'package:inspecta/features/certificate/presentation/pages/certificate_page.dart';
import 'package:inspecta/features/clients/domain/entities/client.dart';
import 'package:inspecta/features/machines/domain/entities/job_machines.dart';
import 'package:inspecta/features/machines/domain/entities/machine_change_failure.dart';
import 'package:inspecta/features/machines/domain/entities/machine_details.dart';
import 'package:inspecta/features/machines/domain/entities/machine_form.dart';
import 'package:inspecta/features/machines/domain/entities/machine_status.dart';
import 'package:inspecta/features/machines/domain/entities/machine_type.dart';
import 'package:inspecta/features/machines/domain/repositories/machines_repository.dart';
import 'package:inspecta/features/machines/domain/usecases/add_job_machine.dart';
import 'package:inspecta/features/machines/domain/usecases/edit_machine_details.dart';
import 'package:inspecta/features/machines/domain/usecases/get_available_machines.dart';
import 'package:inspecta/features/machines/domain/usecases/get_job_machines.dart';
import 'package:inspecta/features/machines/domain/usecases/get_machine_details.dart';
import 'package:inspecta/features/machines/domain/usecases/get_machine_form.dart';
import 'package:inspecta/features/machines/domain/usecases/get_machine_types.dart';
import 'package:inspecta/features/machines/domain/usecases/remove_job_machine.dart';
import 'package:inspecta/features/machines/domain/usecases/save_machine_form.dart';
import 'package:inspecta/features/machines/domain/usecases/start_job_inspection.dart';
import 'package:inspecta/features/machines/domain/usecases/submit_all_machines.dart';
import 'package:inspecta/features/machines/domain/usecases/submit_machine.dart';
import 'package:inspecta/features/machines/presentation/bloc/available_machines_cubit.dart';
import 'package:inspecta/features/machines/presentation/bloc/job_machines_cubit.dart';
import 'package:inspecta/features/machines/presentation/bloc/machine_details_cubit.dart';
import 'package:inspecta/features/machines/presentation/pages/job_machines_page.dart';
import 'package:inspecta/features/machines/presentation/widgets/machine_details_form.dart';
import 'package:inspecta/features/requests/domain/entities/inspection_request.dart';
import 'package:inspecta/features/requests/domain/entities/request_source.dart';
import 'package:inspecta/injection.dart';
import 'package:inspecta/l10n/app_localizations.dart';
import 'package:intl/date_symbol_data_local.dart';

const _forklift = MachineType(name: 'Forklift Truck');
const _eyeBolt = MachineType(name: 'Eye Bolt', aliases: ['Lifting Eye'], isGear: true);

class _Auth extends Cubit<AuthState> implements AuthCubit {
  final UserRole role;

  _Auth(this.role) : super(const AuthUnknown());

  @override
  AppUser? get user => AppUser(id: 'u1', name: 'Omar', email: 'omar@example.com', role: role);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _Repo extends Fake implements MachinesRepository {
  String status = 'in_progress';
  List<MachineSummary> machines = [];
  List<ClientMachine> available = [];
  int loads = 0;
  final registered = <String>[];
  final created = <MachineDetails>[];
  final edited = <(String, MachineDetails)>[];
  final removed = <String>[];

  /// Thrown by the next change instead of an answer.
  MachineChangeFailure? failure;

  /// Holds the answer to a change back until it completes.
  Completer<void>? gate;

  JobMachines get _job => JobMachines(
    requestId: 'job-1',
    requestStatus: status,
    clientName: 'Al Noor',
    location: 'Cairo',
    progress: MachineProgress(total: machines.length),
    machines: machines,
  );

  Future<JobMachines> _answer(List<MachineSummary> after) async {
    await gate?.future;
    if (failure != null) throw failure!;
    machines = after;
    return _job;
  }

  @override
  Future<JobMachines> getMachines(String requestId) async {
    loads++;
    return _job;
  }

  @override
  Future<List<ClientMachine>> getAvailableMachines(String requestId) async => available;

  @override
  Future<List<MachineType>> getMachineTypes() async => const [_forklift, _eyeBolt];

  @override
  Future<JobMachines> addRegisteredMachine(String requestId, String equipmentId) {
    registered.add(equipmentId);
    return _answer([_machine('added'), ...machines]);
  }

  @override
  Future<JobMachines> addNewMachine(String requestId, MachineDetails details) {
    created.add(details);
    return _answer([_machine('added', name: details.name), ...machines]);
  }

  @override
  Future<JobMachines> editMachineDetails(String requestId, String requestItemId, MachineDetails details) {
    edited.add((requestItemId, details));
    return _answer(machines);
  }

  @override
  Future<JobMachines> removeMachine(String requestId, String requestItemId) {
    removed.add(requestItemId);
    return _answer([
      for (final machine in machines)
        if (machine.requestItemId != requestItemId) machine,
    ]);
  }

  @override
  Future<EditableMachineDetails> getMachineDetails(String requestId, MachineSummary machine) async =>
      EditableMachineDetails(
        MachineDetails(
          name: machine.name,
          quantity: machine.quantity,
          serialNumber: machine.serialNumber,
          location: 'Hall 2',
          issueDescription: 'Leaking',
        ),
      );

  // The certificate itself is not under test: it stays loading.
  @override
  Future<MachineForm> getMachineForm(String requestId, String requestItemId) => Completer<MachineForm>().future;
}

MachineSummary _machine(
  String id, {
  String name = 'Forklift Truck',
  MachineStatus status = MachineStatus.notStarted,
  bool canEdit = true,
  bool isGear = false,
  String? serial = 'FK-1',
  int quantity = 1,
}) => MachineSummary(
  requestItemId: id,
  name: name,
  quantity: quantity,
  status: status,
  canEdit: canEdit,
  isGear: isGear,
  serialNumber: serial,
);

final _request = InspectionRequest(
  id: 'job-1',
  source: RequestSource.email,
  clientName: 'Al Noor',
  subject: 'QT-1',
  receivedAt: DateTime(2026, 12, 1),
  location: 'Cairo',
  status: JobStatus.inProgress,
  items: const [],
);

Widget _app(Widget home, {UserRole role = UserRole.inspector}) => BlocProvider<AuthCubit>(
  create: (_) => _Auth(role),
  child: MaterialApp(
    scaffoldMessengerKey: MToast.messengerKey,
    localizationsDelegates: const [
      AppLocalizations.delegate,
      GlobalMaterialLocalizations.delegate,
      GlobalWidgetsLocalizations.delegate,
      GlobalCupertinoLocalizations.delegate,
    ],
    supportedLocales: AppLocalizations.supportedLocales,
    // The empty state and the skeletons move for ever otherwise.
    builder: (context, child) =>
        MediaQuery(data: MediaQuery.of(context).copyWith(disableAnimations: true), child: child!),
    home: home,
  ),
);

/// Lets answers arrive and routes finish; the certificate's skeleton shimmers
/// for ever, so nothing here can wait for everything to settle.
Future<void> _settle(WidgetTester tester) async {
  for (var i = 0; i < 8; i++) {
    await tester.pump(const Duration(milliseconds: 100));
  }
}

void main() {
  late _Repo repo;

  setUpAll(() async => initializeDateFormatting('en'));

  setUp(() {
    repo = _Repo();
    getIt
      ..registerFactoryParam<JobMachinesCubit, String, void>(
        (id, _) => JobMachinesCubit(
          requestId: id,
          getMachines: GetJobMachines(repo),
          startInspection: StartJobInspection(repo),
          submitAll: SubmitAllMachines(repo),
          addMachine: AddJobMachine(repo),
          editDetails: EditMachineDetails(repo),
          removeMachine: RemoveJobMachine(repo),
        ),
      )
      ..registerFactoryParam<AvailableMachinesCubit, String, void>(
        (id, _) => AvailableMachinesCubit(requestId: id, getAvailable: GetAvailableMachines(repo)),
      )
      ..registerFactoryParam<MachineDetailsCubit, String, MachineSummary>(
        (id, machine) => MachineDetailsCubit(requestId: id, machine: machine, getDetails: GetMachineDetails(repo)),
      )
      ..registerLazySingleton(() => GetMachineTypes(repo))
      ..registerFactoryParam<CertificateCubit, InspectionRequest, String>(
        (request, id) => CertificateCubit(
          request: request,
          machine: MachineCertificateSource(
            requestItemId: id,
            getForm: GetMachineForm(repo),
            saveForm: SaveMachineForm(repo),
            submit: SubmitMachine(repo),
          ),
        ),
      );
  });
  tearDown(getIt.reset);

  void phone(WidgetTester tester) {
    tester.view.physicalSize = const Size(390 * 3, 1400 * 3);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
  }

  Future<void> openJob(WidgetTester tester, {UserRole role = UserRole.inspector, bool pdfOnly = false}) async {
    phone(tester);
    await tester.pumpWidget(_app(JobMachinesPage(request: _request, pdfOnly: pdfOnly), role: role));
    await _settle(tester);
  }

  Future<void> pickType(WidgetTester tester, String name) async {
    await tester.tap(find.byIcon(Icons.keyboard_arrow_down_rounded));
    await _settle(tester);
    await tester.tap(find.text(name).last);
    await _settle(tester);
  }

  final addButton = find.widgetWithText(OutlinedButton, 'Add machine');
  final sendButton = find.widgetWithText(FilledButton, 'Add machine');
  Finder field(String key) => find.descendant(of: find.byKey(ValueKey(key)), matching: find.byType(TextField));

  group('the Add machine button', () {
    testWidgets('shows on an empty job in progress, with what to do', (tester) async {
      await openJob(tester);
      expect(find.text('No machines yet'), findsOneWidget);
      expect(find.text('Add the machines you find on site.'), findsOneWidget);
      expect(addButton, findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    for (final (status, shown) in const [
      ('in_progress', true),
      ('certificate_returned', true),
      ('assigned', false),
      ('task_accepted', false),
      ('certificate_submitted', false),
      ('certificate_approved', false),
      ('sent_to_client', false),
    ]) {
      testWidgets('is ${shown ? 'shown' : 'hidden'} while the job is $status', (tester) async {
        repo
          ..status = status
          ..machines = [_machine('m1')];
        await openJob(tester);
        expect(addButton, shown ? findsOneWidget : findsNothing);
      });
    }

    testWidgets("is the inspector's, and not on a list that only opens PDFs", (tester) async {
      await openJob(tester, role: UserRole.technicalManager);
      expect(addButton, findsNothing);
      await tester.pumpWidget(const SizedBox());
      await openJob(tester, pdfOnly: true);
      expect(addButton, findsNothing);
    });
  });

  group('adding', () {
    testWidgets("one of the client's machines, searched by serial number, opens its certificate", (tester) async {
      repo
        ..machines = [_machine('m1')]
        ..available = const [
          ClientMachine(id: 'eq-1', name: 'Scissor Lift', serialNumber: 'SL-1', model: 'GS', manufacturer: 'Genie'),
          ClientMachine(id: 'eq-2', name: 'Mobile Crane', serialNumber: 'MC-9', model: 'LTM'),
        ];
      await openJob(tester);
      await tester.tap(addButton);
      await _settle(tester);

      // First and open, since there are some.
      expect(
        tester.getTopLeft(find.text("The client's machines")).dx,
        lessThan(tester.getTopLeft(find.text('A new machine')).dx),
      );
      final search = find.byType(TextField).first;
      for (final (query, found) in const [('ltm', true), ('crane', true), ('mc-9', true), ('genie', false)]) {
        await tester.enterText(search, query);
        await tester.pump();
        expect(find.text('Mobile Crane'), found ? findsOneWidget : findsNothing, reason: query);
        expect(find.text('Scissor Lift'), findsNothing, reason: query);
      }
      await tester.enterText(search, 'mc-9');
      await tester.pump();
      await tester.tap(find.text('Add'));
      await _settle(tester);

      expect(repo.registered, ['eq-2']);
      expect(tester.widget<CertificatePage>(find.byType(CertificatePage)).requestItemId, 'added');
    });

    testWidgets('a new machine needs its serial number, or the tick that it has none', (tester) async {
      await openJob(tester);
      await tester.tap(addButton);
      await _settle(tester);

      // The client has no machines to choose from: the new one comes first.
      expect(
        tester.getTopLeft(find.text('A new machine')).dx,
        lessThan(tester.getTopLeft(find.text("The client's machines")).dx),
      );
      await tester.tap(sendButton);
      await tester.pump();
      expect(find.text('Choose the type.'), findsOneWidget);

      await pickType(tester, 'Forklift Truck');
      expect(find.text('Quantity'), findsNothing);
      expect(find.textContaining('Enter the serial number'), findsOneWidget);

      await tester.enterText(field('serial'), 'N/A');
      await tester.tap(sendButton);
      await tester.pump();
      expect(find.textContaining('at least one digit'), findsOneWidget);
      expect(repo.created, isEmpty);

      await tester.tap(find.text('No serial number on the machine'));
      await tester.pump();
      await tester.tap(sendButton);
      await _settle(tester);

      expect(repo.created, const [MachineDetails(name: 'Forklift Truck')]);
      expect(tester.widget<CertificatePage>(find.byType(CertificatePage)).requestItemId, 'added');
    });

    testWidgets('a gear is asked for its quantity, also typed in Arabic digits', (tester) async {
      await openJob(tester);
      await tester.tap(addButton);
      await _settle(tester);
      await pickType(tester, 'Eye Bolt');

      expect(field('serial'), findsNothing);
      expect(find.text('No serial number on the machine'), findsNothing);
      for (final wrong in ['', '0', '10001']) {
        await tester.enterText(field('quantity'), wrong);
        await tester.tap(sendButton);
        await tester.pump();
        expect(find.text('Enter a quantity from 1 to 10000.'), findsOneWidget, reason: wrong);
      }
      await tester.enterText(field('quantity'), '١٢');
      await tester.tap(sendButton);
      await _settle(tester);

      expect(repo.created, const [MachineDetails(name: 'Eye Bolt', quantity: 12)]);
    });

    testWidgets('a double tap sends one machine', (tester) async {
      repo.gate = Completer();
      await openJob(tester);
      await tester.tap(addButton);
      await _settle(tester);
      await pickType(tester, 'Eye Bolt');
      await tester.enterText(field('quantity'), '3');

      final spot = tester.getCenter(sendButton);
      await tester.tapAt(spot);
      await tester.tapAt(spot);
      await tester.pump();
      await tester.tapAt(spot);
      await tester.pump();
      expect(repo.created, hasLength(1));

      repo.gate!.complete();
      await _settle(tester);
      expect(repo.created, hasLength(1));
      expect(find.byType(CertificatePage), findsOneWidget);
    });

    testWidgets('a serial number already in the job says so and keeps the form', (tester) async {
      repo.failure = const MachineChangeFailure(
        MachineChangeFailureCode.alreadyInJob,
        detail: 'FK-9 is already in this job.',
      );
      await openJob(tester);
      await tester.tap(addButton);
      await _settle(tester);
      await pickType(tester, 'Forklift Truck');
      await tester.enterText(field('serial'), 'FK-9');
      await tester.tap(sendButton);
      await _settle(tester);

      expect(find.text('FK-9 is already in this job.'), findsOneWidget);
      expect(find.text('FK-9'), findsOneWidget);
      expect(find.byType(CertificatePage), findsNothing);
    });

    for (final (code, message) in const [
      (MachineChangeFailureCode.jobNotOpen, 'The job was submitted.'),
      (MachineChangeFailureCode.conflict, 'This machine is already in the job'),
    ]) {
      testWidgets('${code.name} goes back to the list, read again', (tester) async {
        repo
          ..available = const [ClientMachine(id: 'eq-1', name: 'Scissor Lift')]
          ..failure = MachineChangeFailure(code, detail: 'The job was submitted.');
        await openJob(tester);
        await tester.tap(addButton);
        await _settle(tester);
        await tester.tap(find.text('Add'));
        await _settle(tester);

        expect(find.text(message), findsOneWidget);
        expect(find.text("The client's machines"), findsNothing);
        expect(repo.loads, 2);
      });
    }
  });

  group('correcting and removing', () {
    testWidgets('are offered by canEdit, removing only before the certificate is started', (tester) async {
      repo.machines = [
        _machine('new'),
        _machine('draft', status: MachineStatus.draft),
        _machine('locked', status: MachineStatus.submitted, canEdit: false),
      ];
      await openJob(tester);
      expect(find.text('Edit details'), findsNWidgets(2));
      expect(find.text('Remove'), findsOneWidget);
    });

    testWidgets('a removal is confirmed first', (tester) async {
      repo.machines = [_machine('m1')];
      await openJob(tester);
      await tester.tap(find.text('Remove'));
      await _settle(tester);
      await tester.tap(find.text('Cancel'));
      await _settle(tester);
      expect(repo.removed, isEmpty);

      await tester.tap(find.text('Remove'));
      await _settle(tester);
      await tester.tap(find.text('Remove').last);
      await _settle(tester);
      expect(repo.removed, ['m1']);
      expect(find.text('No machines yet'), findsOneWidget);
    });

    testWidgets('a correction sends back what the form does not show', (tester) async {
      repo.machines = [_machine('m1', quantity: 2)];
      await openJob(tester);
      await tester.tap(find.text('Edit details'));
      await _settle(tester);
      expect(find.text('Hall 2'), findsOneWidget);
      await tester.enterText(field('serial'), 'FK-2');
      await tester.tap(find.text('Save details'));
      await _settle(tester);

      expect(repo.edited, const [
        (
          'm1',
          MachineDetails(
            name: 'Forklift Truck',
            quantity: 2,
            serialNumber: 'FK-2',
            location: 'Hall 2',
            issueDescription: 'Leaking',
          ),
        ),
      ]);
      expect(find.byType(MachineDetailsForm), findsNothing);
    });

    testWidgets("a gear's serial numbers are kept, though the form does not ask for them", (tester) async {
      repo.machines = [_machine('g1', name: 'Eye Bolt', isGear: true, serial: 'A1, A2', quantity: 2)];
      await openJob(tester);
      await tester.tap(find.text('Edit details'));
      await _settle(tester);
      await tester.enterText(field('quantity'), '3');
      await tester.tap(find.text('Save details'));
      await _settle(tester);

      expect(repo.edited.single.$2.quantity, 3);
      expect(repo.edited.single.$2.serialNumber, 'A1, A2');
    });
  });
}
