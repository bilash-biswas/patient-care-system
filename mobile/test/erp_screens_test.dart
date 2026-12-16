import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patient_management_app/core/network/dio_client.dart';
import 'package:patient_management_app/data/datasources/local/shared_prefs.dart';
import 'package:patient_management_app/data/datasources/remote/erp_api_service.dart';
import 'package:patient_management_app/domain/entities/user_entity.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/views/erp/erp_billing_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_emergency_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_hub_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_ipd_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_laboratory_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_pharmacy_screen.dart';
import 'package:patient_management_app/presentation/views/erp/erp_radiology_screen.dart';

class _InMemorySharedPrefs implements SharedPrefs {
  final Map<String, String> _store = {};

  @override
  Future<bool> clear() async {
    _store.clear();
    return true;
  }

  @override
  Future<String?> getString(String key) async => _store[key];

  @override
  Future<bool> remove(String key) async {
    _store.remove(key);
    return true;
  }

  @override
  Future<bool> setString(String key, String value) async {
    _store[key] = value;
    return true;
  }
}

class _RecordedCall {
  final String method;
  final String path;
  final Map<String, dynamic> headers;
  final dynamic data;

  _RecordedCall(this.method, this.path, this.headers, this.data);
}

class _RoutingFakeAdapter implements HttpClientAdapter {
  final List<_RecordedCall> calls = [];
  final Map<String, dynamic> Function(RequestOptions options) responder;

  _RoutingFakeAdapter(this.responder);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    calls.add(_RecordedCall(
      options.method,
      options.path,
      Map<String, dynamic>.from(options.headers),
      options.data,
    ));
    final body = responder(options);
    return ResponseBody.fromBytes(
      utf8.encode(jsonEncode(body)),
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

ErpApiService _createStubErpApi({
  List<String> permissions = const ['*'],
  List<_RecordedCall>? outCalls,
}) {
  final adapter = _RoutingFakeAdapter((options) {
    final path = options.path;
    if (path == '/v1/branches') {
      return {
        'success': true,
        'data': [
          {'id': 'b-1', 'code': 'MAIN', 'name': 'Main Hospital', 'isActive': true},
          {'id': 'b-2', 'code': 'NORTH', 'name': 'North Clinic', 'isActive': true},
        ],
      };
    }
    if (path == '/v1/rbac/my-permissions') {
      return {
        'success': true,
        'data': {'activeBranchId': 'b-1', 'permissions': permissions},
      };
    }
    if (path == '/v1/staff') {
      return {
        'success': true,
        'data': [
          {'id': 's-1', 'userId': 'u-doc-1', 'employeeCode': 'DOC-01', 'designation': 'Senior Physician'},
        ],
      };
    }
    if (path == '/v1/patients') {
      return {
        'success': true,
        'data': {
          'totalCount': 42,
          'items': [
            {
              'id': 'pat-1',
              'mrn': 'HSP-2026-000001',
              'firstName': 'Elena',
              'lastName': 'Vance',
              'gender': 'Female',
              'dateOfBirth': '1991-03-14',
            },
          ],
        },
      };
    }
    if (path == '/v1/ipd/census') {
      return {
        'success': true,
        'data': [
          {
            'wardId': 'w-1',
            'wardCode': 'WARD-ICU',
            'wardName': 'Intensive Care',
            'totalBeds': 10,
            'occupiedBeds': 5,
            'availableBeds': 4,
            'cleaningBeds': 1,
          },
        ],
      };
    }
    if (path == '/v1/ipd/wards') {
      return {
        'success': true,
        'data': [
          {
            'id': 'w-1',
            'code': 'WARD-ICU',
            'name': 'Intensive Care',
            'wardType': 'ICU',
            'floorLabel': 'Floor 3',
            'defaultDailyRate': 450,
            'beds': [
              {'id': 'bed-1', 'bedNumber': 'ICU-01', 'bedType': 'ICU', 'effectiveDailyRate': 450, 'status': 'AVAILABLE'},
              {'id': 'bed-2', 'bedNumber': 'ICU-02', 'bedType': 'ICU', 'effectiveDailyRate': 450, 'status': 'OCCUPIED'},
            ],
          },
        ],
      };
    }
    if (path == '/v1/ipd/admissions') {
      return {
        'success': true,
        'data': {
          'items': [
            {
              'id': 'adm-1',
              'admissionNumber': 'ADM-2026-0001',
              'currentWardName': 'Intensive Care',
              'currentBedNumber': 'ICU-02',
              'admissionType': 'EMERGENCY',
              'status': 'ADMITTED',
              'admittingDiagnosis': 'Acute Pneumonia',
            },
          ],
        },
      };
    }
    if (path == '/v1/er/board') {
      return {
        'success': true,
        'data': {
          'totalActive': 2,
          'esi1Count': 1,
          'esi2Count': 1,
          'untriagedCount': 0,
          'visits': [
            {
              'id': 'er-1',
              'visitNumber': 'ER-2026-0001',
              'isUnknownPatient': true,
              'temporaryAlias': 'JOHN-DOE-01',
              'arrivalMode': 'AMBULANCE',
              'chiefComplaint': 'Severe chest trauma',
              'esiTriageLevel': 1,
              'assignedBay': 'RESUS-1',
              'status': 'TRIAGED',
              'waitMinutes': 4,
            },
            {
              'id': 'er-2',
              'visitNumber': 'ER-2026-0002',
              'patientId': '12345678-1234-1234-1234-123456789012',
              'isUnknownPatient': false,
              'arrivalMode': 'WALK_IN',
              'chiefComplaint': 'High fever',
              'esiTriageLevel': 2,
              'assignedBay': 'BAY-A1',
              'status': 'TRIAGED',
              'waitMinutes': 12,
            },
          ],
        },
      };
    }
    if (path == '/v1/lab/orders') {
      return {
        'success': true,
        'data': {
          'items': [
            {
              'id': 'lab-ord-1',
              'orderNumber': 'LAB-2026-0001',
              'priority': 'STAT',
              'status': 'IN_LAB',
              'clinicalIndication': 'Rule out sepsis',
              'samples': [
                {'id': 'smp-1', 'barcode': 'SMP-001', 'sampleType': 'BLOOD', 'status': 'COLLECTED'},
              ],
              'items': [
                {
                  'id': 'item-1',
                  'testCode': 'WBC',
                  'testName': 'White Blood Cell Count',
                  'unit': '10^9/L',
                  'currentResult': {
                    'numericValue': 22.5,
                    'referenceRangeText': '4.0 - 11.0',
                    'flag': 'CRITICAL_HIGH',
                    'isVerified': false,
                  },
                },
              ],
            },
          ],
        },
      };
    }
    if (path == '/v1/lab/catalog') {
      return {
        'success': true,
        'data': [
          {
            'id': 'cat-1',
            'testCode': 'CBC',
            'name': 'Complete Blood Count',
            'department': 'HEMATOLOGY',
            'sampleType': 'BLOOD',
            'loincCode': '58410-2',
            'defaultPrice': 25,
            'turnaroundHours': 2,
          },
        ],
      };
    }
    if (path == '/v1/radiology/orders') {
      return {
        'success': true,
        'data': {
          'items': [
            {
              'id': 'rad-1',
              'orderNumber': 'RAD-2026-0001',
              'accessionNumber': 'ACC-1001',
              'modality': 'CT',
              'procedureName': 'CT Chest w/ Contrast',
              'priority': 'STAT',
              'status': 'REPORT_DRAFT',
              'study': {
                'studyInstanceUid': '1.2.826.0.1.3680043.8.498.999',
                'seriesCount': 3,
                'instanceCount': 120,
              },
              'currentReport': {
                'version': 1,
                'status': 'DRAFT',
                'findings': 'Pulmonary embolism suspected',
                'impression': 'Acute PE',
                'isCriticalFinding': true,
              },
            },
          ],
        },
      };
    }
    if (path == '/v1/radiology/catalog') {
      return {
        'success': true,
        'data': [
          {
            'id': 'proc-1',
            'procedureCode': 'CT-CHEST',
            'name': 'CT Chest w/ Contrast',
            'modality': 'CT',
            'bodyPart': 'CHEST',
            'cptCode': '71260',
            'defaultPrice': 320,
            'turnaroundHours': 4,
          },
        ],
      };
    }
    if (path == '/v1/pharmacy/formulary') {
      return {
        'success': true,
        'data': [
          {
            'id': 'drug-1',
            'drugCode': 'PARA-500',
            'genericName': 'Paracetamol',
            'strength': '500mg',
            'defaultUnitPrice': 1.5,
          },
        ],
      };
    }
    if (path == '/v1/pharmacy/batches') {
      return {
        'success': true,
        'data': [
          {
            'id': 'batch-1',
            'drugCode': 'PARA-500',
            'genericName': 'Paracetamol',
            'batchNumber': 'LOT-2026A',
            'expiryDate': '2027-06-30',
            'storeLocationCode': 'MAIN_PHARMACY',
            'quantityOnHand': 250,
            'sellingPrice': 1.5,
          },
        ],
      };
    }
    if (path == '/v1/pharmacy/alerts') {
      return {
        'success': true,
        'data': {'lowStockCount': 2, 'nearExpiryCount': 1, 'expiredCount': 0, 'alerts': []},
      };
    }
    if (path == '/v1/pharmacy/refills') {
      return {
        'success': true,
        'data': [
          {
            'id': 'ref-1',
            'prescriptionId': 'abcdef12-3456-7890-abcd-ef1234567890',
            'status': 'PENDING',
            'notes': 'Running low',
          },
        ],
      };
    }
    if (path == '/v1/billing/charge-master') {
      return {
        'success': true,
        'data': [
          {
            'id': 'cm-1',
            'itemCode': 'CONS-01',
            'name': 'Specialist Consultation',
            'serviceCategory': 'CONSULTATION',
            'cptCode': '99213',
            'unitPrice': 75,
            'taxRatePct': 0,
          },
        ],
      };
    }
    if (path == '/v1/billing/invoices') {
      return {
        'success': true,
        'data': {
          'items': [
            {
              'id': 'inv-1',
              'invoiceNumber': 'INV-2026-0001',
              'status': 'PENDING',
              'totalAmount': 75.0,
              'paidAmount': 0.0,
              'balanceDue': 75.0,
              'lines': [
                {'description': 'Specialist Consultation', 'quantity': 1, 'lineTotal': 75.0},
              ],
            },
          ],
        },
      };
    }
    return {'success': true, 'data': {'id': 'ok-1'}};
  });

  if (outCalls != null) {
    // expose underlying list reference
    outCalls.clear();
  }
  final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5278/api'))
    ..httpClientAdapter = adapter;
  final service = ErpApiService(dioClient: DioClient.forTesting(dio));
  if (outCalls != null) {
    // attach hook via interceptor to mirror calls into outCalls
    dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (opt, handler) {
          outCalls.add(_RecordedCall(
            opt.method,
            opt.path,
            Map<String, dynamic>.from(opt.headers),
            opt.data,
          ));
          handler.next(opt);
        },
      ),
    );
  }
  return service;
}

UserEntity _makeUser(String role) => UserEntity(
      id: 'user-1',
      email: 'user@hospital.com',
      username: 'user1',
      firstName: 'Test',
      lastName: role,
      role: role,
      isActive: true,
      createdAt: DateTime(2026, 1, 1),
    );

Widget _wrapScreen(
  Widget child, {
  required ErpApiService api,
  required String role,
  List<String> permissions = const ['*'],
}) {
  final prefs = _InMemorySharedPrefs();
  return ProviderScope(
    overrides: [
      erpApiServiceProvider.overrideWithValue(api),
      currentUserProvider.overrideWithValue(_makeUser(role)),
      erpContextProvider.overrideWith((ref) {
        final notifier = ErpContextNotifier(api, prefs);
        notifier.loadContext();
        return notifier;
      }),
    ],
    child: MaterialApp(home: child),
  );
}

void main() {
  group('ErpContextNotifier state & branch switching', () {
    test('loads branches, persists active branch, switches branch, and resets cleanly', () async {
      final api = _createStubErpApi(permissions: ['patients.mpi.read', 'ipd.ward.read']);
      final prefs = _InMemorySharedPrefs();
      final notifier = ErpContextNotifier(api, prefs);

      await notifier.loadContext();
      expect(notifier.state.isLoaded, isTrue);
      expect(notifier.state.branches, hasLength(2));
      expect(notifier.state.activeBranchId, 'b-1');
      expect(await prefs.getString('activeBranchId'), 'b-1');
      expect(notifier.state.hasPermission('ipd.ward.read', userRole: 'Nurse'), isTrue);
      expect(notifier.state.hasPermission('billing.invoice.read', userRole: 'Nurse'), isFalse);

      await notifier.selectBranch('b-2');
      expect(notifier.state.activeBranchId, 'b-2');
      expect(notifier.state.activeBranch?.code, 'NORTH');
      expect(await prefs.getString('activeBranchId'), 'b-2');

      notifier.reset();
      expect(notifier.state.branches, isEmpty);
      expect(notifier.state.isLoaded, isFalse);
    });
  });

  group('ErpApiService mutation & idempotency wire contracts', () {
    test('forwards Idempotency-Key on Pharmacy dispense and Billing payments/refunds', () async {
      final calls = <_RecordedCall>[];
      final api = _createStubErpApi(outCalls: calls);

      await api.dispenseMedications({'patientId': 'p-1', 'lines': []}, 'DSP-TEST-1');
      await api.collectInvoicePayment('inv-1', {'amount': 50, 'paymentMethod': 'CASH'}, 'PAY-TEST-2');
      await api.refundInvoicePayment('inv-1', {'amount': 10, 'paymentMethod': 'CASH'}, 'RFD-TEST-3');
      await api.transferIpdBed('adm-1', 'bed-2', 'Step down');
      await api.recordErTriage('er-1', {'esiLevel': 1});
      await api.identifyErPatient('er-1', 'pat-1');
      await api.verifyLabResult('item-1');
      await api.finalizeRadiologyReport('rad-1');

      expect(calls[0].method, 'POST');
      expect(calls[0].path, '/v1/pharmacy/dispense');
      expect(calls[0].headers['Idempotency-Key'], 'DSP-TEST-1');

      expect(calls[1].path, '/v1/billing/invoices/inv-1/payments');
      expect(calls[1].headers['Idempotency-Key'], 'PAY-TEST-2');

      expect(calls[2].path, '/v1/billing/invoices/inv-1/refunds');
      expect(calls[2].headers['Idempotency-Key'], 'RFD-TEST-3');

      expect(calls[3].path, '/v1/ipd/admissions/adm-1/transfer');
      expect(calls[4].path, '/v1/er/visits/er-1/triage');
      expect(calls[5].method, 'PATCH');
      expect(calls[5].path, '/v1/er/visits/er-1/identify');
      expect(calls[6].path, '/v1/lab/order-items/item-1/verify');
      expect(calls[7].path, '/v1/radiology/orders/rad-1/report/finalize');
    });
  });

  group('Mobile ERP Screen Widget Tests', () {
    testWidgets('ErpHubScreen displays live KPIs and all 9 modules for Admin', (tester) async {
      final adminApi = _createStubErpApi(permissions: ['*']);
      await tester.pumpWidget(_wrapScreen(const ErpHubScreen(), api: adminApi, role: 'Admin'));
      await tester.pumpAndSettle();

      expect(find.text('Hospital ERP Hub'), findsOneWidget);
      expect(find.text('42'), findsOneWidget);
      expect(find.text('50%'), findsOneWidget);
      expect(find.text('Clinical & Patient ERP Workspaces (9)'), findsOneWidget);
    });

    testWidgets('ErpHubScreen filters modules strictly by Pharmacist RBAC permissions', (tester) async {
      final pharmApi = _createStubErpApi(permissions: ['pharmacy.formulary.read']);
      await tester.pumpWidget(
        _wrapScreen(const ErpHubScreen(), api: pharmApi, role: 'Pharmacist', permissions: ['pharmacy.formulary.read']),
      );
      await tester.pumpAndSettle();

      expect(find.text('Clinical & Patient ERP Workspaces (1)'), findsOneWidget);
      expect(find.text('Pharmacy FEFO'), findsOneWidget);
      expect(find.text('ERP Billing'), findsNothing);
    });

    testWidgets('ErpIpdScreen renders Ward Bed Map and Admissions tabs', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpIpdScreen(), api: api, role: 'Nurse'));
      await tester.pumpAndSettle();

      expect(find.text('WARD-ICU — Intensive Care'), findsOneWidget);
      expect(find.text('ICU-01'), findsOneWidget);
      expect(find.text('ICU-02'), findsOneWidget);

      await tester.tap(find.text('Admissions'));
      await tester.pumpAndSettle();
      expect(find.textContaining('ADM-2026-0001'), findsOneWidget);
      expect(find.text('eMAR'), findsOneWidget);
    });

    testWidgets('ErpEmergencyScreen renders ESI board and Link MPI button for unknown trauma', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpEmergencyScreen(), api: api, role: 'Doctor'));
      await tester.pumpAndSettle();

      expect(find.textContaining('JOHN-DOE-01'), findsOneWidget);
      expect(find.text('Severe chest trauma'), findsOneWidget);
      expect(find.text('Link MPI'), findsOneWidget);
      expect(find.text('ESI-1'), findsOneWidget);
    });

    testWidgets('ErpLaboratoryScreen renders orders, critical flags, and LOINC catalog', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpLaboratoryScreen(), api: api, role: 'LabTechnician'));
      await tester.pumpAndSettle();

      expect(find.text('LAB-2026-0001'), findsOneWidget);
      expect(find.text('CRITICAL HIGH'), findsOneWidget);
      expect(find.text('Verify'), findsOneWidget);

      await tester.tap(find.text('LOINC Catalog'));
      await tester.pumpAndSettle();
      expect(find.text('CBC — Complete Blood Count'), findsOneWidget);
    });

    testWidgets('ErpRadiologyScreen renders DICOM orders, critical finding badge, and catalog', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpRadiologyScreen(), api: api, role: 'Doctor'));
      await tester.pumpAndSettle();

      expect(find.textContaining('RAD-2026-0001'), findsOneWidget);
      expect(find.text('CRITICAL'), findsOneWidget);
      expect(find.text('Finalize'), findsOneWidget);

      await tester.tap(find.text('Modality Catalog'));
      await tester.pumpAndSettle();
      expect(find.text('CT-CHEST — CT Chest w/ Contrast'), findsOneWidget);
    });

    testWidgets('ErpPharmacyScreen renders FEFO alert banner, Batches, and Refills tabs', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpPharmacyScreen(), api: api, role: 'Pharmacist'));
      await tester.pumpAndSettle();

      expect(find.textContaining('Low Stock: 2'), findsOneWidget);
      expect(find.text('Dispense (FEFO)'), findsOneWidget);

      await tester.tap(find.text('Batches'));
      await tester.pumpAndSettle();
      expect(find.textContaining('LOT-2026A'), findsOneWidget);

      await tester.tap(find.text('Refills'));
      await tester.pumpAndSettle();
      expect(find.text('Approve'), findsOneWidget);
    });

    testWidgets('ErpBillingScreen renders Invoices, Tariffs, and Cashier Shifts tabs', (tester) async {
      final api = _createStubErpApi();
      await tester.pumpWidget(_wrapScreen(const ErpBillingScreen(), api: api, role: 'BillingCashier'));
      await tester.pumpAndSettle();

      expect(find.text('INV-2026-0001'), findsOneWidget);
      expect(find.text('Collect'), findsOneWidget);

      await tester.tap(find.text('Tariffs'));
      await tester.pumpAndSettle();
      expect(find.text('CONS-01 — Specialist Consultation'), findsOneWidget);

      await tester.tap(find.text('Shifts'));
      await tester.pumpAndSettle();
      expect(find.text('Open Cashier Shift'), findsNWidgets(2));
    });
  });
}
