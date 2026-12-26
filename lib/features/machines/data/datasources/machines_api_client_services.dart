import 'package:dio/dio.dart';
import 'package:retrofit/retrofit.dart';

import '../../../../core/networking/api_urls.dart';

part 'machines_api_client_services.g.dart';

@RestApi()
abstract class MachinesApiClientServices {
  factory MachinesApiClientServices(Dio dio, {String? baseUrl}) = _MachinesApiClientServices;

  /// The machines to inspect on a job, one row each, with the job's progress
  /// and the buttons the current user may press.
  @GET('${ApiUrls.quotationQueue}/{requestId}/machines')
  Future<dynamic> getMachines(@Path('requestId') String requestId);

  /// Adds a machine found on site: a registered one of the client
  /// (`equipmentId`) or a new one by its details. Answers (201) with the
  /// whole list, as [getMachines].
  @POST('${ApiUrls.quotationQueue}/{requestId}/machines')
  Future<dynamic> addMachine(
    @Path('requestId') String requestId,
    @Body() Map<String, dynamic> body,
  );

  /// The client's registered machines that are not in the job yet.
  @GET('${ApiUrls.quotationQueue}/{requestId}/available-machines')
  Future<dynamic> getAvailableMachines(@Path('requestId') String requestId);

  /// The kinds of machine the catalogue knows.
  @GET(ApiUrls.machineTypes)
  Future<dynamic> getMachineTypes();

  /// The job's request; its `items` are the job's machines, by the same ids,
  /// with the details the machine list leaves out (the location).
  @GET('${ApiUrls.requests}/{requestId}')
  Future<dynamic> getRequest(@Path('requestId') String requestId);

  /// Corrects a machine's details. A field left out is cleared. Answers with
  /// the whole list.
  @PUT('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}/details')
  Future<dynamic> editMachineDetails(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
    @Body() Map<String, dynamic> body,
  );

  /// Takes a machine out of the job, before its certificate is started.
  /// Answers with the whole list.
  @DELETE('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}')
  Future<dynamic> removeMachine(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
  );

  /// One machine's whole form: header, technical fields, checklist and what
  /// was saved so far.
  @GET('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}')
  Future<dynamic> getMachineForm(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
  );

  /// Saves a partial update of the machine's form; answers with the form as
  /// it now stands.
  @PUT('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}')
  Future<dynamic> saveMachineForm(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
    @Body() Map<String, dynamic> body,
  );

  /// Submits the machine's certificate to the technical manager (no body).
  @POST('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}/submit')
  Future<dynamic> submitMachine(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
  );

  /// The machine's certificate as a PDF: marked DRAFT until it is approved,
  /// then the stored final file.
  @GET('${ApiUrls.quotationQueue}/{requestId}/machines/{requestItemId}/pdf')
  @DioResponseType(ResponseType.bytes)
  Future<List<int>> getMachinePdf(
    @Path('requestId') String requestId,
    @Path('requestItemId') String requestItemId,
  );

  /// The technical manager approves every certificate of the job at once,
  /// all or nothing. The body is optional: the signature as an array of
  /// strokes (never an image) and whether to remember it.
  @POST('${ApiUrls.quotationQueue}/{requestId}/approve-all')
  Future<dynamic> approveAll(
    @Path('requestId') String requestId,
    @Body() Map<String, dynamic> body,
  );

  /// The technical manager sends the whole job back to its inspector with a
  /// required note and, optionally, a comment per machine.
  @POST('${ApiUrls.quotationQueue}/{requestId}/return-to-inspector')
  Future<dynamic> returnToInspector(
    @Path('requestId') String requestId,
    @Body() Map<String, dynamic> body,
  );

  /// The email that would go to the client: `to`, subject, text and
  /// attachments.
  @GET('${ApiUrls.quotationQueue}/{requestId}/deliver-to-client/preview')
  Future<dynamic> getDeliveryPreview(@Path('requestId') String requestId);

  /// The coordinator hands the job's certificates to the client; the job
  /// becomes `sent_to_client`. The body is optional: `sentTo` and `message`.
  @POST('${ApiUrls.quotationQueue}/{requestId}/deliver-to-client')
  Future<dynamic> deliverToClient(
    @Path('requestId') String requestId,
    @Body() Map<String, dynamic> body,
  );

  /// The inspector sends every certificate of the job to the technical
  /// manager together, all or nothing (no body).
  @POST('${ApiUrls.quotationQueue}/{requestId}/submit-all')
  Future<dynamic> submitAll(@Path('requestId') String requestId);

  /// Begins the inspection (no body); safe to call again.
  @POST('${ApiUrls.quotationQueue}/{requestId}/start-inspection')
  Future<dynamic> startInspection(@Path('requestId') String requestId);
}
