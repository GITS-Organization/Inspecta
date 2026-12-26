import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:get_it/get_it.dart';

import 'core/framework/app_cubit.dart';
import 'core/framework/app_preferences.dart';
import 'core/networking/dio_factory.dart';
import 'features/auth/data/datasources/auth_api_client_services.dart';
import 'features/auth/data/datasources/auth_local_datasource.dart';
import 'features/auth/data/datasources/signature_local_datasource.dart';
import 'features/auth/data/repositories/auth_repository_impl.dart';
import 'features/auth/domain/repositories/auth_repository.dart';
import 'features/auth/domain/usecases/get_current_user.dart';
import 'features/auth/domain/usecases/reset_password.dart';
import 'features/auth/domain/usecases/sign_in.dart';
import 'features/auth/domain/usecases/refresh_session.dart';
import 'features/auth/domain/usecases/sign_out.dart';
import 'features/auth/presentation/bloc/auth_cubit.dart';
import 'features/auth/presentation/bloc/forgot_password_cubit.dart';
import 'features/auth/presentation/bloc/my_signature_cubit.dart';
import 'features/auth/presentation/bloc/profile_stats_cubit.dart';
import 'features/auth/presentation/bloc/sign_in_cubit.dart';
import 'features/certificate/domain/machine_certificate_source.dart';
import 'features/certificate/presentation/bloc/certificate_cubit.dart';
import 'features/clients/data/datasources/clients_api_client_services.dart';
import 'features/clients/data/repositories/clients_repository_impl.dart';
import 'features/clients/domain/entities/client.dart';
import 'features/clients/domain/repositories/clients_repository.dart';
import 'features/clients/domain/usecases/add_client_email.dart';
import 'features/clients/domain/usecases/get_client_emails.dart';
import 'features/clients/domain/usecases/get_client_machines.dart';
import 'features/clients/domain/usecases/get_clients.dart';
import 'features/clients/domain/usecases/remove_client_email.dart';
import 'features/clients/presentation/bloc/client_emails_cubit.dart';
import 'features/coordinator/data/datasources/coordinator_api_client_services.dart';
import 'features/coordinator/data/repositories/coordinator_repository_impl.dart';
import 'features/coordinator/domain/repositories/coordinator_repository.dart';
import 'features/coordinator/domain/usecases/list_inspectors.dart';
import 'features/coordinator/presentation/bloc/assign_inspector_cubit.dart';
import 'features/job_reports/data/datasources/job_reports_api_client_services.dart';
import 'features/job_reports/data/repositories/job_reports_repository_impl.dart';
import 'features/job_reports/domain/repositories/job_reports_repository.dart';
import 'features/job_reports/domain/usecases/delete_job_report.dart';
import 'features/job_reports/domain/usecases/download_job_report.dart';
import 'features/job_reports/domain/usecases/download_job_reports_zip.dart';
import 'features/job_reports/domain/usecases/get_job_reports.dart';
import 'features/job_reports/domain/usecases/upload_job_report.dart';
import 'features/job_reports/presentation/bloc/job_reports_cubit.dart';
import 'features/machines/data/datasources/machines_api_client_services.dart';
import 'features/machines/data/repositories/machines_repository_impl.dart';
import 'features/machines/domain/repositories/machines_repository.dart';
import 'features/machines/domain/entities/job_machines.dart';
import 'features/machines/domain/usecases/add_job_machine.dart';
import 'features/machines/domain/usecases/approve_all_machines.dart';
import 'features/machines/domain/usecases/deliver_to_client.dart';
import 'features/machines/domain/usecases/edit_machine_details.dart';
import 'features/machines/domain/usecases/get_available_machines.dart';
import 'features/machines/domain/usecases/get_delivery_preview.dart';
import 'features/machines/domain/usecases/return_job_to_inspector.dart';
import 'features/machines/domain/usecases/get_job_machines.dart';
import 'features/machines/domain/usecases/get_machine_form.dart';
import 'features/machines/domain/usecases/get_machine_details.dart';
import 'features/machines/domain/usecases/get_machine_pdf.dart';
import 'features/machines/domain/usecases/get_machine_types.dart';
import 'features/machines/domain/usecases/remove_job_machine.dart';
import 'features/machines/domain/usecases/save_machine_form.dart';
import 'features/machines/domain/usecases/submit_all_machines.dart';
import 'features/machines/domain/usecases/submit_machine.dart';
import 'features/machines/domain/usecases/start_job_inspection.dart';
import 'features/machines/presentation/bloc/available_machines_cubit.dart';
import 'features/machines/presentation/bloc/job_machines_cubit.dart';
import 'features/machines/presentation/bloc/machine_details_cubit.dart';
import 'features/queue/data/datasources/queue_api_client_services.dart';
import 'features/queue/data/repositories/queue_repository_impl.dart';
import 'features/queue/domain/repositories/queue_repository.dart';
import 'features/queue/domain/usecases/get_queue.dart';
import 'features/queue/domain/usecases/get_to_review.dart';
import 'features/queue/presentation/bloc/coordinator_queue_cubit.dart';
import 'features/coordinator/presentation/bloc/delivery_email_cubit.dart';
import 'features/coordinator/presentation/bloc/send_certificate_cubit.dart';
import 'features/inspector/presentation/bloc/certificates_list_cubit.dart';
import 'features/inspector/presentation/bloc/inspector_tasks_cubit.dart';
import 'features/quotation/data/datasources/quotation_api_client_services.dart';
import 'features/quotation/data/repositories/quotation_repository_impl.dart';
import 'features/quotation/domain/entities/quotation.dart';
import 'features/quotation/domain/repositories/quotation_repository.dart';
import 'features/quotation/domain/usecases/dismiss_client_reply.dart';
import 'features/quotation/domain/usecases/get_quotation_board.dart';
import 'features/quotation/domain/usecases/get_request_quotes.dart';
import 'features/quotation/domain/usecases/reopen_quotation.dart';
import 'features/quotation/domain/usecases/get_quote_email.dart';
import 'features/quotation/domain/usecases/get_quote_pdf.dart';
import 'features/quotation/domain/usecases/get_quotations.dart';
import 'features/quotation/domain/usecases/update_offer.dart';
import 'features/quotation/domain/usecases/log_client_response.dart';
import 'features/quotation/domain/usecases/send_new_price.dart';
import 'features/quotation/domain/usecases/send_quotation.dart';
import 'features/quotation/presentation/bloc/quotation_detail_cubit.dart';
import 'features/quotation/presentation/bloc/quotation_form_cubit.dart';
import 'features/quotation/presentation/bloc/quotations_list_cubit.dart';
import 'features/requests/data/datasources/requests_api_client_services.dart';
import 'features/requests/data/repositories/requests_repository_impl.dart';
import 'features/requests/domain/entities/inspection_request.dart';
import 'features/requests/domain/repositories/requests_repository.dart';
import 'features/requests/domain/usecases/assign_inspector.dart';
import 'features/requests/domain/usecases/autofill_request.dart';
import 'features/requests/domain/usecases/complete_intake.dart';
import 'features/requests/domain/usecases/confirm_request.dart';
import 'features/requests/domain/usecases/delete_request.dart';
import 'features/requests/domain/usecases/get_machine_suggestions.dart';
import 'features/requests/domain/usecases/get_triaged_requests.dart';
import 'features/requests/domain/usecases/get_request_detail.dart';
import 'features/requests/presentation/bloc/request_suggestions_cubit.dart';
import 'features/requests/presentation/bloc/requests_list_cubit.dart';
import 'features/technical_manager/presentation/bloc/review_detail_cubit.dart';
import 'features/technical_manager/presentation/bloc/review_queue_cubit.dart';
import 'features/technical_manager/presentation/bloc/review_summary_cubit.dart';

final getIt = GetIt.instance;

/// Manual DI wiring. Must complete before [App] is built, since [AppCubit]
/// reads [AppPreferences] synchronously in its constructor.
Future<void> setupDependencies() async {
  const storage = FlutterSecureStorage();
  final preferences = AppPreferences(storage);
  await preferences.init();

  getIt.registerSingleton<AppPreferences>(preferences);
  getIt.registerSingleton<AppCubit>(AppCubit(preferences));

  _registerAuth(storage);
  _registerRequests();
  _registerClients();
  _registerQuotation();
  _registerCoordinator();
  _registerQueue();
  _registerMachines();
  _registerJobReports();
  _registerProfile(storage);
  _registerInspector();
  _registerCertificate();
  _registerTechnicalManager();
}

void _registerAuth(FlutterSecureStorage storage) {
  getIt
    ..registerLazySingleton(() => AuthApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton(() => AuthLocalDataSource(storage))
    ..registerLazySingleton<AuthRepository>(
      () => AuthRepositoryImpl(getIt(), getIt()),
    )
    ..registerLazySingleton(() => SignIn(getIt()))
    ..registerLazySingleton(() => SignOut(getIt()))
    ..registerLazySingleton(() => RefreshSession(getIt()))
    ..registerLazySingleton(() => GetCurrentUser(getIt()))
    ..registerLazySingleton(() => ResetPassword(getIt()))
    ..registerLazySingleton(() => AuthCubit(getIt(), getIt()))
    ..registerFactory(() => SignInCubit(getIt()))
    ..registerFactory(() => ForgotPasswordCubit(getIt()));
}

void _registerRequests() {
  getIt
    ..registerLazySingleton(() => RequestsApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<RequestsRepository>(
      () => RequestsRepositoryImpl(getIt()),
    )
    ..registerLazySingleton(() => GetTriagedRequests(getIt()))
    ..registerLazySingleton(() => ConfirmRequest(getIt()))
    ..registerLazySingleton(() => DeleteRequest(getIt()))
    ..registerLazySingleton(() => GetRequestDetail(getIt()))
    ..registerLazySingleton(() => AssignInspector(getIt()))
    ..registerLazySingleton(() => CompleteIntake(getIt()))
    ..registerLazySingleton(() => GetMachineSuggestions(getIt()))
    ..registerLazySingleton(() => AutofillRequest(getIt()))
    ..registerFactory(() => RequestsListCubit(getIt(), getIt(), getIt()))
    ..registerFactoryParam<RequestSuggestionsCubit, InspectionRequest, void>(
      (request, _) => RequestSuggestionsCubit(
        request: request,
        getSuggestions: getIt(),
        autofill: getIt(),
        completeIntake: getIt(),
        getRequest: getIt(),
      ),
    );
}

void _registerClients() {
  getIt
    ..registerLazySingleton(() => ClientsApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<ClientsRepository>(() => ClientsRepositoryImpl(getIt()))
    ..registerLazySingleton(() => GetClients(getIt()))
    ..registerLazySingleton(() => GetClientMachines(getIt()))
    ..registerLazySingleton(() => GetClientEmails(getIt()))
    ..registerLazySingleton(() => AddClientEmail(getIt()))
    ..registerLazySingleton(() => RemoveClientEmail(getIt()))
    ..registerFactoryParam<ClientEmailsCubit, Client, void>(
      (client, _) => ClientEmailsCubit(
        client: client,
        getClientEmails: getIt(),
        addClientEmail: getIt(),
        removeClientEmail: getIt(),
      ),
    );
}

void _registerQuotation() {
  getIt
    ..registerLazySingleton(() => QuotationApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<QuotationRepository>(
      () => QuotationRepositoryImpl(getIt()),
    )
    ..registerLazySingleton(() => GetQuotations(getIt()))
    ..registerLazySingleton(() => SendQuotation(getIt(), getIt()))
    ..registerLazySingleton(() => LogClientResponse(getIt()))
    ..registerLazySingleton(() => SendNewPrice(getIt()))
    ..registerLazySingleton(() => GetRequestQuotes(getIt()))
    ..registerLazySingleton(() => ReopenQuotation(getIt()))
    ..registerLazySingleton(() => DismissClientReply(getIt()))
    ..registerLazySingleton(() => GetQuotationBoard(getIt()))
    ..registerFactory(() => QuotationsListCubit(getIt()))
    ..registerLazySingleton(() => UpdateOffer(getIt()))
    ..registerLazySingleton(() => GetQuotePdf(getIt()))
    ..registerLazySingleton(() => GetQuoteEmail(getIt()))
    ..registerFactoryParam<QuotationFormCubit, InspectionRequest, String?>(
      (request, quotationId) => QuotationFormCubit(
        request: request,
        quotationId: quotationId,
        sendQuotation: getIt(),
        updateOffer: getIt(),
        getQuotePdf: getIt(),
        getQuoteEmail: getIt(),
        getRequestDetail: getIt(),
      ),
    )
    ..registerFactoryParam<
      QuotationDetailCubit,
      String,
      ({Quotation? quotation, InspectionRequest? request})
    >(
      (requestId, seed) => QuotationDetailCubit(
        requestId: requestId,
        quotation: seed.quotation,
        request: seed.request,
        logClientResponse: getIt(),
        sendNewPrice: getIt(),
        sendQuotation: getIt(),
        getRequestQuotes: getIt(),
        getRequestDetail: getIt(),
        reopenQuotation: getIt(),
        dismissClientReply: getIt(),
      ),
    );
}

void _registerMachines() {
  getIt
    ..registerLazySingleton(() => MachinesApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<MachinesRepository>(() => MachinesRepositoryImpl(getIt()))
    ..registerLazySingleton(() => GetJobMachines(getIt()))
    ..registerLazySingleton(() => GetMachineForm(getIt()))
    ..registerLazySingleton(() => GetMachinePdf(getIt()))
    ..registerLazySingleton(() => StartJobInspection(getIt()))
    ..registerLazySingleton(() => SaveMachineForm(getIt()))
    ..registerLazySingleton(() => SubmitMachine(getIt()))
    ..registerLazySingleton(() => SubmitAllMachines(getIt()))
    ..registerLazySingleton(() => GetAvailableMachines(getIt()))
    ..registerLazySingleton(() => GetMachineTypes(getIt()))
    ..registerLazySingleton(() => AddJobMachine(getIt()))
    ..registerLazySingleton(() => GetMachineDetails(getIt()))
    ..registerLazySingleton(() => EditMachineDetails(getIt()))
    ..registerLazySingleton(() => RemoveJobMachine(getIt()))
    ..registerLazySingleton(() => GetDeliveryPreview(getIt()))
    ..registerLazySingleton(() => DeliverToClient(getIt()))
    ..registerLazySingleton(() => ApproveAllMachines(getIt()))
    ..registerLazySingleton(() => ReturnJobToInspector(getIt()))
    ..registerFactoryParam<JobMachinesCubit, String, void>(
      (requestId, _) => JobMachinesCubit(
        requestId: requestId,
        getMachines: getIt(),
        startInspection: getIt(),
        submitAll: getIt(),
        addMachine: getIt(),
        editDetails: getIt(),
        removeMachine: getIt(),
      ),
    )
    ..registerFactoryParam<AvailableMachinesCubit, String, void>(
      (requestId, _) => AvailableMachinesCubit(requestId: requestId, getAvailable: getIt()),
    )
    ..registerFactoryParam<MachineDetailsCubit, String, MachineSummary>(
      (requestId, machine) => MachineDetailsCubit(requestId: requestId, machine: machine, getDetails: getIt()),
    );
}

void _registerJobReports() {
  getIt
    ..registerLazySingleton(() => JobReportsApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<JobReportsRepository>(() => JobReportsRepositoryImpl(getIt()))
    ..registerLazySingleton(() => GetJobReports(getIt()))
    ..registerLazySingleton(() => UploadJobReport(getIt()))
    ..registerLazySingleton(() => DeleteJobReport(getIt()))
    ..registerLazySingleton(() => DownloadJobReport(getIt()))
    ..registerLazySingleton(() => DownloadJobReportsZip(getIt()))
    ..registerFactoryParam<JobReportsCubit, String, void>(
      (requestId, _) => JobReportsCubit(
        requestId: requestId,
        getJobReports: getIt(),
        uploadJobReport: getIt(),
        deleteJobReport: getIt(),
        downloadJobReport: getIt(),
        downloadJobReportsZip: getIt(),
      ),
    );
}

void _registerQueue() {
  getIt
    ..registerLazySingleton(() => QueueApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<QueueRepository>(() => QueueRepositoryImpl(getIt()))
    ..registerLazySingleton(() => GetQueue(getIt()))
    ..registerLazySingleton(() => GetToReview(getIt()))
    ..registerFactory(() => CoordinatorQueueCubit(getIt()));
}

void _registerCoordinator() {
  getIt
    ..registerLazySingleton(() => CoordinatorApiClientServices(DioFactory.getDio()))
    ..registerLazySingleton<CoordinatorRepository>(
      () => CoordinatorRepositoryImpl(getIt()),
    )
    ..registerLazySingleton(() => ListInspectors(getIt()))
    ..registerFactoryParam<SendCertificateCubit, InspectionRequest, void>(
      (request, _) => SendCertificateCubit(request: request, getJobMachines: getIt()),
    )
    ..registerFactoryParam<DeliveryEmailCubit, String, void>(
      (requestId, _) => DeliveryEmailCubit(
        requestId: requestId,
        getDeliveryPreview: getIt(),
        deliverToClient: getIt(),
      ),
    )
    ..registerFactoryParam<AssignInspectorCubit, InspectionRequest, String?>(
      (request, preselectedInspectorId) => AssignInspectorCubit(
        request: request,
        preselectedInspectorId: preselectedInspectorId,
        listInspectors: getIt(),
        assignInspector: getIt(),
      ),
    );
}

void _registerProfile(FlutterSecureStorage storage) {
  getIt
    ..registerLazySingleton(() => SignatureLocalDataSource(storage))
    ..registerFactory(() => ProfileStatsCubit(getIt(), getIt()))
    ..registerFactoryParam<MySignatureCubit, String, void>(
      (userId, _) => MySignatureCubit(getIt(), userId),
    );
}

void _registerInspector() {
  getIt
    ..registerFactory(
      () => InspectorTasksCubit(
        inspectorId: getIt<AuthCubit>().user!.id,
        getQueue: getIt(),
      ),
    )
    ..registerFactory(
      () => CertificatesListCubit(inspectorId: getIt<AuthCubit>().user!.id, getQueue: getIt()),
    );
}

void _registerCertificate() {
  getIt
    ..registerFactoryParam<CertificateCubit, InspectionRequest, String>(
      (request, requestItemId) => CertificateCubit(
        request: request,
        machine: MachineCertificateSource(
          requestItemId: requestItemId,
          getForm: getIt(),
          saveForm: getIt(),
          submit: getIt(),
        ),
      ),
    );
}

void _registerTechnicalManager() {
  getIt
    ..registerFactory(() => ReviewQueueCubit(getIt(), getIt()))
    ..registerFactoryParam<ReviewSummaryCubit, InspectionRequest, void>(
      (request, _) => ReviewSummaryCubit(
        request: request,
        userId: getIt<AuthCubit>().user?.id ?? '',
        getToReview: getIt(),
        getJobMachines: getIt(),
        approveAllMachines: getIt(),
        returnJobToInspector: getIt(),
        signatures: getIt(),
      ),
    )
    ..registerFactoryParam<ReviewDetailCubit, InspectionRequest, String>(
      (request, requestItemId) => ReviewDetailCubit(
        request: request,
        requestItemId: requestItemId,
        reviewerName: getIt<AuthCubit>().user?.name ?? '',
        getMachineForm: getIt(),
      ),
    );
}
