import 'package:dio/dio.dart';
import 'package:patient_management_app/core/constants/api_constants.dart';
import 'package:patient_management_app/core/network/dio_client.dart';

class ErpApiService {
  final DioClient _dio;

  ErpApiService({required DioClient dioClient}) : _dio = dioClient;

  List<Map<String, dynamic>> _extractList(dynamic data) {
    if (data is List) {
      return data.whereType<Map<String, dynamic>>().toList();
    }
    if (data is Map<String, dynamic>) {
      final inner = data['data'];
      if (inner is List) {
        return inner.whereType<Map<String, dynamic>>().toList();
      }
      if (inner is Map<String, dynamic> && inner['items'] is List) {
        return (inner['items'] as List).whereType<Map<String, dynamic>>().toList();
      }
    }
    return const [];
  }

  Map<String, dynamic> _extractMap(dynamic data) {
    if (data is Map<String, dynamic>) {
      final inner = data['data'];
      if (inner is Map<String, dynamic>) return inner;
      return data;
    }
    return const {};
  }

  // ── Identity, Branches & RBAC ──────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getBranches() async {
    final res = await _dio.get(ApiConstants.v1Branches);
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getDepartments(String branchId) async {
    final res = await _dio.get('${ApiConstants.v1Branches}/$branchId/departments');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> getMyPermissions() async {
    final res = await _dio.get(ApiConstants.v1MyPermissions);
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getStaff({String? branchId}) async {
    final res = await _dio.get(
      ApiConstants.v1Staff,
      queryParameters: {
        if (branchId != null && branchId.isNotEmpty) 'branchId': branchId,
      },
    );
    return _extractList(res.data);
  }

  // ── Global Patient MPI ─────────────────────────────────────────────────────
  Future<({List<Map<String, dynamic>> items, int totalCount})> searchPatientsMpi({
    String? search,
    bool includeMerged = false,
    int page = 1,
    int pageSize = 30,
  }) async {
    final res = await _dio.get(
      ApiConstants.v1Patients,
      queryParameters: {
        if (search != null && search.trim().isNotEmpty) 'search': search.trim(),
        'includeMerged': includeMerged,
        'page': page,
        'pageSize': pageSize,
      },
    );
    final data = _extractMap(res.data);
    final items = (data['items'] is List)
        ? (data['items'] as List).whereType<Map<String, dynamic>>().toList()
        : _extractList(res.data);
    final total = (data['totalCount'] as num?)?.toInt() ?? items.length;
    return (items: items, totalCount: total);
  }

  Future<Map<String, dynamic>> getPatientMpiById(String id) async {
    final res = await _dio.get('${ApiConstants.v1Patients}/$id');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> getPatientMpiByMrn(String mrn) async {
    final res = await _dio.get('${ApiConstants.v1Patients}/by-mrn/${Uri.encodeComponent(mrn)}');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> registerPatientMpi(Map<String, dynamic> payload) async {
    final res = await _dio.post(ApiConstants.v1Patients, data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> updatePatientMpi(String id, Map<String, dynamic> payload) async {
    final res = await _dio.put('${ApiConstants.v1Patients}/$id', data: payload);
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getPatientAllergies(String patientId) async {
    final res = await _dio.get('${ApiConstants.v1Patients}/$patientId/allergies');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> addPatientAllergy(String patientId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Patients}/$patientId/allergies', data: payload);
    return _extractMap(res.data);
  }

  Future<void> removePatientAllergy(String patientId, String allergyId) async {
    await _dio.delete('${ApiConstants.v1Patients}/$patientId/allergies/$allergyId');
  }

  Future<List<Map<String, dynamic>>> getPatientConsents(String patientId) async {
    final res = await _dio.get('${ApiConstants.v1Patients}/$patientId/consents');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> recordPatientConsent(String patientId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Patients}/$patientId/consents', data: payload);
    return _extractMap(res.data);
  }

  // ── OPD Live Queue & Appointments ──────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getOpdQueueBoard({String? departmentId, String? date}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Opd}/queue/board',
      queryParameters: {
        if (departmentId != null && departmentId.isNotEmpty) 'departmentId': departmentId,
        if (date != null && date.isNotEmpty) 'date': date,
      },
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> checkInOpdQueue(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Opd}/queue/check-in', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> callOpdQueueToken(String tokenId, {String? roomLabel}) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Opd}/queue/$tokenId/call',
      data: {'roomLabel': roomLabel},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> updateOpdQueueTokenStatus(String tokenId, String status) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Opd}/queue/$tokenId/status',
      data: {'status': status},
    );
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getOpdAppointments({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Opd}/appointments',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> bookOpdAppointment(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Opd}/appointments', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> transitionOpdAppointmentStatus(String id, String status) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Opd}/appointments/$id/status',
      data: {'status': status},
    );
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getDoctorAvailableSlots(String staffId, String date) async {
    final res = await _dio.get(
      '${ApiConstants.v1Opd}/doctors/$staffId/slots',
      queryParameters: {'date': date},
    );
    return _extractList(res.data);
  }

  // ── Clinical EMR ───────────────────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getEncounters({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Clinical}/encounters',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> openEncounter(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Clinical}/encounters', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> getEncounterById(String id) async {
    final res = await _dio.get('${ApiConstants.v1Clinical}/encounters/$id');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> recordVitals(String encounterId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Clinical}/encounters/$encounterId/vitals', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> createClinicalNote(String encounterId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Clinical}/encounters/$encounterId/notes', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> updateClinicalNote(String noteId, Map<String, dynamic> payload) async {
    final res = await _dio.put('${ApiConstants.v1Clinical}/notes/$noteId', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> signClinicalNote(String noteId, {String? staffId}) async {
    final res = await _dio.post(
      '${ApiConstants.v1Clinical}/notes/$noteId/sign',
      data: {'staffId': staffId},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> addNoteAddendum(String noteId, String addendumText) async {
    final res = await _dio.post(
      '${ApiConstants.v1Clinical}/notes/$noteId/addenda',
      data: {'addendumText': addendumText},
    );
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> searchIcd10(String query) async {
    final res = await _dio.get(
      '${ApiConstants.v1Clinical}/icd10',
      queryParameters: {'q': query},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> addEncounterDiagnosis(String encounterId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Clinical}/encounters/$encounterId/diagnoses', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> issueClinicalPrescription(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Clinical}/prescriptions', data: payload);
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getClinicalPrescriptions({String? patientId}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Clinical}/prescriptions',
      queryParameters: {
        if (patientId != null && patientId.isNotEmpty) 'patientId': patientId,
        'pageSize': 25,
      },
    );
    return _extractList(res.data);
  }

  // ── IPD Bed Census & eMAR ──────────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getIpdWards() async {
    final res = await _dio.get('${ApiConstants.v1Ipd}/wards');
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getIpdCensus() async {
    final res = await _dio.get('${ApiConstants.v1Ipd}/census');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> updateIpdBedStatus(String bedId, String status) async {
    final res = await _dio.patch('${ApiConstants.v1Ipd}/beds/$bedId/status', data: {'status': status});
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getIpdAdmissions({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Ipd}/admissions',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> getAdmissionById(String id) async {
    final res = await _dio.get('${ApiConstants.v1Ipd}/admissions/$id');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> admitPatient(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Ipd}/admissions', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> transferIpdBed(String admissionId, String targetBedId, String reason) async {
    final res = await _dio.post(
      '${ApiConstants.v1Ipd}/admissions/$admissionId/transfer',
      data: {'targetBedId': targetBedId, 'reason': reason},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> recordIpdMar(String admissionId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Ipd}/admissions/$admissionId/mar', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> addIpdNursingNote(String admissionId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Ipd}/admissions/$admissionId/nursing-notes', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> dischargeIpdPatient(String admissionId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Ipd}/admissions/$admissionId/discharge', data: payload);
    return _extractMap(res.data);
  }

  // ── Emergency Department (ER) ──────────────────────────────────────────────
  Future<Map<String, dynamic>> getErTrackingBoardSummary() async {
    final res = await _dio.get('${ApiConstants.v1Er}/board');
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getErTrackingBoard() async {
    final res = await _dio.get('${ApiConstants.v1Er}/board');
    final map = _extractMap(res.data);
    if (map['visits'] is List) {
      return (map['visits'] as List).whereType<Map<String, dynamic>>().toList();
    }
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> registerErArrival(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Er}/visits', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> recordErTriage(String visitId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Er}/visits/$visitId/triage', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> identifyErPatient(String visitId, String patientId) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Er}/visits/$visitId/identify',
      data: {'patientId': patientId},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> executeErDisposition(String visitId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Er}/visits/$visitId/disposition', data: payload);
    return _extractMap(res.data);
  }

  // ── Laboratory LIS ─────────────────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getLabCatalog() async {
    final res = await _dio.get('${ApiConstants.v1Lab}/catalog');
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getLabOrders({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Lab}/orders',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> createLabOrder(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Lab}/orders', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> collectLabSample(String orderId, String sampleType) async {
    final res = await _dio.post(
      '${ApiConstants.v1Lab}/orders/$orderId/samples',
      data: {'sampleType': sampleType},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> receiveLabSample(String sampleId, bool accepted) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Lab}/samples/$sampleId/receive',
      data: {'accepted': accepted},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> enterLabResult(String itemId, Map<String, dynamic> payload) async {
    final res = await _dio.put('${ApiConstants.v1Lab}/order-items/$itemId/result', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> verifyLabResult(String itemId) async {
    final res = await _dio.post('${ApiConstants.v1Lab}/order-items/$itemId/verify');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> amendLabResult(String itemId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Lab}/order-items/$itemId/amend', data: payload);
    return _extractMap(res.data);
  }

  // ── Radiology RIS / PACS ───────────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getRadiologyCatalog() async {
    final res = await _dio.get('${ApiConstants.v1Radiology}/catalog');
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getRadiologyOrders({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Radiology}/orders',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> createRadiologyOrder(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Radiology}/orders', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> attachDicomStudy(String orderId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Radiology}/orders/$orderId/study', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> saveRadiologyReportDraft(String orderId, Map<String, dynamic> payload) async {
    final res = await _dio.put('${ApiConstants.v1Radiology}/orders/$orderId/report', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> finalizeRadiologyReport(String orderId) async {
    final res = await _dio.post('${ApiConstants.v1Radiology}/orders/$orderId/report/finalize');
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> addRadiologyReportAddendum(String orderId, Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Radiology}/orders/$orderId/report/addendum', data: payload);
    return _extractMap(res.data);
  }

  // ── Pharmacy FEFO ──────────────────────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getPharmacyFormulary() async {
    final res = await _dio.get('${ApiConstants.v1Pharmacy}/formulary');
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getDrugBatches() async {
    final res = await _dio.get('${ApiConstants.v1Pharmacy}/batches');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> getPharmacyAlerts({int expiryDays = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Pharmacy}/alerts',
      queryParameters: {'expiryDays': expiryDays},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> receiveDrugBatch(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Pharmacy}/batches', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> dispenseMedications(
    Map<String, dynamic> payload,
    String idempotencyKey,
  ) async {
    final res = await _dio.post(
      '${ApiConstants.v1Pharmacy}/dispense',
      data: payload,
      options: Options(headers: {'Idempotency-Key': idempotencyKey}),
    );
    return _extractMap(res.data);
  }

  Future<List<Map<String, dynamic>>> getPharmacyRefills() async {
    final res = await _dio.get('${ApiConstants.v1Pharmacy}/refills');
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> createPharmacyRefill(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Pharmacy}/refills', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> decidePharmacyRefill(String id, bool approve, String? notes) async {
    final res = await _dio.patch(
      '${ApiConstants.v1Pharmacy}/refills/$id/decision',
      data: {'approve': approve, 'decisionNotes': notes},
    );
    return _extractMap(res.data);
  }

  // ── ERP Billing & Cashier Shifts ───────────────────────────────────────────
  Future<List<Map<String, dynamic>>> getChargeMaster() async {
    final res = await _dio.get('${ApiConstants.v1Billing}/charge-master');
    return _extractList(res.data);
  }

  Future<List<Map<String, dynamic>>> getErpInvoices({int pageSize = 30}) async {
    final res = await _dio.get(
      '${ApiConstants.v1Billing}/invoices',
      queryParameters: {'pageSize': pageSize},
    );
    return _extractList(res.data);
  }

  Future<Map<String, dynamic>> createErpInvoice(Map<String, dynamic> payload) async {
    final res = await _dio.post('${ApiConstants.v1Billing}/invoices', data: payload);
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> applyInvoiceDiscount(String id, double amount) async {
    final res = await _dio.post(
      '${ApiConstants.v1Billing}/invoices/$id/discount',
      data: {'amount': amount},
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> collectInvoicePayment(
    String id,
    Map<String, dynamic> payload,
    String idempotencyKey,
  ) async {
    final res = await _dio.post(
      '${ApiConstants.v1Billing}/invoices/$id/payments',
      data: payload,
      options: Options(headers: {'Idempotency-Key': idempotencyKey}),
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> refundInvoicePayment(
    String id,
    Map<String, dynamic> payload,
    String idempotencyKey,
  ) async {
    final res = await _dio.post(
      '${ApiConstants.v1Billing}/invoices/$id/refunds',
      data: payload,
      options: Options(headers: {'Idempotency-Key': idempotencyKey}),
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> openCashierShift(double openingFloat, {String? branchId}) async {
    final res = await _dio.post(
      '${ApiConstants.v1Billing}/shifts/open',
      data: {
        'openingFloat': openingFloat,
        if (branchId != null && branchId.isNotEmpty) 'branchId': branchId,
      },
    );
    return _extractMap(res.data);
  }

  Future<Map<String, dynamic>> closeCashierShift(String shiftId, double countedCash) async {
    final res = await _dio.post(
      '${ApiConstants.v1Billing}/shifts/$shiftId/close',
      data: {'countedCash': countedCash},
    );
    return _extractMap(res.data);
  }
}
