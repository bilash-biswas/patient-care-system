import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patient_management_app/core/constants/api_constants.dart';
import 'package:patient_management_app/core/network/dio_client.dart';
import 'package:patient_management_app/data/datasources/remote/appointment_remote_data_source.dart';
import 'package:patient_management_app/data/datasources/remote/auth_remote_data_source.dart';
import 'package:patient_management_app/data/datasources/remote/erp_api_service.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/router/app_router.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class _CapturedRequest {
  final String method;
  final String path;
  final dynamic data;
  final Map<String, dynamic> headers;

  _CapturedRequest({
    required this.method,
    required this.path,
    required this.data,
    required this.headers,
  });
}

class _FakeHttpClientAdapter implements HttpClientAdapter {
  final Map<String, dynamic> responseBody;
  _CapturedRequest? lastRequest;

  _FakeHttpClientAdapter(this.responseBody);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    lastRequest = _CapturedRequest(
      method: options.method,
      path: options.path,
      data: options.data,
      headers: Map<String, dynamic>.from(options.headers),
    );
    final bytes = utf8.encode(jsonEncode(responseBody));
    return ResponseBody.fromBytes(
      bytes,
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  group('ERP API Constants & Idempotency', () {
    test('defines all Clinical & Patient ERP v1 endpoints and hub origin', () {
      expect(ApiConstants.v1Branches, '/v1/branches');
      expect(ApiConstants.v1MyPermissions, '/v1/rbac/my-permissions');
      expect(ApiConstants.v1Patients, '/v1/patients');
      expect(ApiConstants.v1Opd, '/v1/opd');
      expect(ApiConstants.v1Clinical, '/v1/clinical');
      expect(ApiConstants.v1Pharmacy, '/v1/pharmacy');
      expect(ApiConstants.v1Lab, '/v1/lab');
      expect(ApiConstants.v1Ipd, '/v1/ipd');
      expect(ApiConstants.v1Er, '/v1/er');
      expect(ApiConstants.v1Radiology, '/v1/radiology');
      expect(ApiConstants.v1Billing, '/v1/billing');
      expect(ApiConstants.hubOrigin.endsWith('/api'), isFalse);
    });

    test('newIdempotencyKey produces unique prefixed keys', () {
      final k1 = DioClient.newIdempotencyKey('PAY');
      final k2 = DioClient.newIdempotencyKey('PAY');
      expect(k1.startsWith('PAY-'), isTrue);
      expect(k2.startsWith('PAY-'), isTrue);
      expect(k1, isNot(equals(k2)));
    });
  });

  group('12-Role Hospital ERP Routing', () {
    test('routes every Hospital ERP role to the expected home destination', () {
      expect(resolveHomeRouteForRole(null), '/login');
      expect(resolveHomeRouteForRole(''), '/login');
      expect(resolveHomeRouteForRole('Admin'), '/admin');
      expect(resolveHomeRouteForRole('SuperAdmin'), '/admin');
      expect(resolveHomeRouteForRole('BranchAdmin'), '/admin');
      expect(resolveHomeRouteForRole('Doctor'), '/doctor');
      expect(resolveHomeRouteForRole('Nurse'), '/nurse');
      expect(resolveHomeRouteForRole('Patient'), '/patient');

      for (final erpRole in const [
        'Pharmacist',
        'LabTechnician',
        'Pathologist',
        'BillingCashier',
        'BillingSupervisor',
        'Receptionist',
        'Storekeeper',
        'Radiologist',
      ]) {
        expect(resolveHomeRouteForRole(erpRole), '/erp', reason: 'Role $erpRole should route to /erp');
      }
    });
  });

  group('ErpContextState RBAC Permissions', () {
    test('enforces exact permissions, wildcard, and Admin/SuperAdmin bypass', () {
      const restricted = ErpContextState(
        permissions: ['patients.mpi.read', 'opd.queue.read'],
      );
      expect(restricted.hasPermission('patients.mpi.read', userRole: 'Receptionist'), isTrue);
      expect(restricted.hasPermission('billing.invoice.read', userRole: 'Receptionist'), isFalse);
      expect(restricted.hasPermission('billing.invoice.read', userRole: 'Admin'), isTrue);
      expect(restricted.hasPermission('billing.invoice.read', userRole: 'SuperAdmin'), isTrue);
      expect(restricted.hasPermission(null, userRole: 'Receptionist'), isTrue);

      const wildcard = ErpContextState(permissions: ['*']);
      expect(wildcard.hasPermission('pharmacy.dispense.execute', userRole: 'BranchAdmin'), isTrue);
    });
  });

  group('Backend Sync Fixes (Wire Contract Verification)', () {
    test('updateAppointmentStatus sends PUT to /appointments/{id}/status with JSON string body', () async {
      final adapter = _FakeHttpClientAdapter({
        'success': true,
        'data': {
          'id': 'appt-1',
          'patientId': 'p-1',
          'patientName': 'Elena Vance',
          'doctorId': 'd-1',
          'doctorName': 'Dr. House',
          'reason': 'Follow-up',
          'appointmentDate': '2026-12-16T00:00:00Z',
          'startTime': '09:00:00',
          'endTime': '09:30:00',
          'status': 'Completed',
          'createdAt': '2026-12-15T10:00:00Z',
        },
      });
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5278/api'))
        ..httpClientAdapter = adapter;
      final ds = AppointmentRemoteDataSourceImpl(dioClient: DioClient.forTesting(dio));

      final updated = await ds.updateAppointmentStatus('appt-1', 'Completed');
      expect(updated.status, 'Completed');
      expect(adapter.lastRequest?.method, 'PUT');
      expect(adapter.lastRequest?.path, '/appointments/appt-1/status');
      expect(adapter.lastRequest?.data, '"Completed"');
    });

    test('AuthRemoteDataSource.logout handles ApiResponse<string> without bool cast crash', () async {
      final adapter = _FakeHttpClientAdapter({
        'success': true,
        'message': 'Token revoked successfully',
        'data': 'Revoked',
      });
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5278/api'))
        ..httpClientAdapter = adapter;
      final ds = AuthRemoteDataSourceImpl(dioClient: DioClient.forTesting(dio));

      final ok = await ds.logout();
      expect(ok, isTrue);
      expect(adapter.lastRequest?.method, 'POST');
      expect(adapter.lastRequest?.path, '/auth/revoke-token');
    });

    test('ErpApiService.getErTrackingBoard unwraps visits from ErTrackingBoardDto', () async {
      final adapter = _FakeHttpClientAdapter({
        'success': true,
        'data': {
          'totalActive': 1,
          'esi1Count': 1,
          'visits': [
            {
              'id': 'er-1',
              'visitNumber': 'ER-2026-0001',
              'esiTriageLevel': 1,
              'chiefComplaint': 'Trauma',
            },
          ],
        },
      });
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5278/api'))
        ..httpClientAdapter = adapter;
      final api = ErpApiService(dioClient: DioClient.forTesting(dio));

      final visits = await api.getErTrackingBoard();
      expect(visits, hasLength(1));
      expect(visits.first['visitNumber'], 'ER-2026-0001');
    });
  });

  group('Shared ERP Widgets', () {
    testWidgets('ErpStatusChip and ErpKpiCard render in light and dark themes', (tester) async {
      for (final brightness in [Brightness.light, Brightness.dark]) {
        await tester.pumpWidget(
          MaterialApp(
            theme: ThemeData(brightness: brightness),
            home: const Scaffold(
              body: Column(
                children: [
                  ErpStatusChip(status: 'PAID'),
                  ErpStatusChip(status: 'CRITICAL_HIGH'),
                  ErpStatusChip(status: 'ESI-1'),
                  ErpKpiCard(
                    label: 'IPD Occupancy',
                    value: '68%',
                    sublabel: '34 / 50 beds',
                    icon: Icons.bed_outlined,
                    color: AppColors.primary,
                  ),
                ],
              ),
            ),
          ),
        );

        expect(find.text('PAID'), findsOneWidget);
        expect(find.text('CRITICAL HIGH'), findsOneWidget);
        expect(find.text('ESI-1'), findsOneWidget);
        expect(find.text('IPD Occupancy'), findsOneWidget);
        expect(find.text('68%'), findsOneWidget);
      }
    });
  });
}
