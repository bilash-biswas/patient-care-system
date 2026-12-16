import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpIpdScreen extends ConsumerStatefulWidget {
  const ErpIpdScreen({super.key});

  @override
  ConsumerState<ErpIpdScreen> createState() => _ErpIpdScreenState();
}

class _ErpIpdScreenState extends ConsumerState<ErpIpdScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabController;
  List<Map<String, dynamic>> _wards = const [];
  List<Map<String, dynamic>> _census = const [];
  List<Map<String, dynamic>> _admissions = const [];
  List<Map<String, dynamic>> _staff = const [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _tabController = TabController(length: 2, vsync: this);
    Future.microtask(_loadAll);
  }

  @override
  void dispose() {
    _tabController.dispose();
    super.dispose();
  }

  Future<void> _loadAll() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final branchId = ref.read(erpContextProvider).activeBranchId;
      final results = await Future.wait([
        api.getIpdWards(),
        api.getIpdCensus(),
        api.getIpdAdmissions(pageSize: 40),
        api.getStaff(branchId: branchId).catchError((_) => <Map<String, dynamic>>[]),
      ]);
      if (!mounted) return;
      setState(() {
        _wards = results[0];
        _census = results[1];
        _admissions = results[2];
        _staff = results[3];
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'IPD load error: $e', isError: true);
    }
  }

  List<Map<String, dynamic>> _availableBeds() {
    final list = <Map<String, dynamic>>[];
    for (final w in _wards) {
      final beds = (w['beds'] as List?)?.whereType<Map<String, dynamic>>() ?? const [];
      for (final b in beds) {
        if ((b['status'] ?? '').toString().toUpperCase() == 'AVAILABLE') {
          list.add({
            ...b,
            'wardLabel': '${w['code']} — ${w['name']}',
          });
        }
      }
    }
    return list;
  }

  String _resolveDefaultDoctorId() {
    if (_staff.isNotEmpty) {
      final first = _staff.first;
      return (first['userId'] ?? first['id'] ?? '').toString();
    }
    return ref.read(currentUserProvider)?.id ?? '';
  }

  Color _bedColor(String status) {
    switch (status.toUpperCase()) {
      case 'AVAILABLE':
        return AppColors.success;
      case 'OCCUPIED':
        return AppColors.error;
      case 'CLEANING':
        return AppColors.warning;
      default:
        return AppColors.textSecondary;
    }
  }

  Future<void> _onTapBed(Map<String, dynamic> ward, Map<String, dynamic> bed) async {
    final status = (bed['status'] ?? '').toString().toUpperCase();
    final bedId = bed['id'].toString();
    final bedNo = (bed['bedNumber'] ?? '-').toString();

    if (status == 'AVAILABLE') {
      await _openAdmitModal(preselectedBedId: bedId, preselectedBedLabel: '${ward['code']} / $bedNo');
      return;
    }

    await showModalBottomSheet<void>(
      context: context,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(22)),
      ),
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(20),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      'Bed $bedNo (${ward['name']})',
                      style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                    ),
                  ),
                  ErpStatusChip(status: status),
                ],
              ),
              const SizedBox(height: 12),
              Text(
                'Bed Type: ${bed['bedType'] ?? 'STANDARD'} · Rate: \$${bed['effectiveDailyRate'] ?? 0}/day',
                style: const TextStyle(fontSize: 13),
              ),
              const SizedBox(height: 16),
              if (status != 'OCCUPIED') ...[
                FilledButton.icon(
                  onPressed: () async {
                    Navigator.pop(ctx);
                    try {
                      await ref.read(erpApiServiceProvider).updateIpdBedStatus(bedId, 'AVAILABLE');
                      if (mounted) {
                        showErpSnack(context, 'Bed $bedNo marked AVAILABLE');
                        _loadAll();
                      }
                    } catch (e) {
                      if (mounted) showErpSnack(context, 'Bed update failed: $e', isError: true);
                    }
                  },
                  icon: const Icon(Icons.check_circle_outline),
                  label: const Text('Mark Bed Clean & Available'),
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: () async {
                    final target = status == 'CLEANING' ? 'MAINTENANCE' : 'CLEANING';
                    Navigator.pop(ctx);
                    try {
                      await ref.read(erpApiServiceProvider).updateIpdBedStatus(bedId, target);
                      if (mounted) {
                        showErpSnack(context, 'Bed $bedNo set to $target');
                        _loadAll();
                      }
                    } catch (e) {
                      if (mounted) showErpSnack(context, 'Bed update failed: $e', isError: true);
                    }
                  },
                  child: Text(status == 'CLEANING' ? 'Move to Maintenance' : 'Set to Cleaning'),
                ),
              ] else
                const Text(
                  'Bed is currently occupied. Manage transfer or discharge from the Admissions tab.',
                  style: TextStyle(fontSize: 12, color: AppColors.textSecondary),
                ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _openAdmitModal({String? preselectedBedId, String? preselectedBedLabel}) async {
    final availBeds = _availableBeds();
    if (preselectedBedId == null && availBeds.isEmpty) {
      showErpSnack(context, 'No AVAILABLE beds found in active branch.', isError: true);
      return;
    }

    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    String? selectedBedId = preselectedBedId ?? availBeds.first['id'].toString();
    String selectedDoctorId = _resolveDefaultDoctorId();
    String admissionType = 'ELECTIVE';
    final diagCtrl = TextEditingController();

    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setM) => Padding(
          padding: EdgeInsets.only(
            left: 16,
            right: 16,
            top: 16,
            bottom: MediaQuery.of(ctx).viewInsets.bottom + 20,
          ),
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  'Admit ${patient.fullName}',
                  style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                ),
                Text(
                  'MRN: ${patient.mrn}',
                  style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                ),
                const SizedBox(height: 12),
                if (preselectedBedLabel != null)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Chip(
                      avatar: const Icon(Icons.bed_rounded, size: 16),
                      label: Text('Selected Bed: $preselectedBedLabel'),
                    ),
                  )
                else
                  DropdownButtonFormField<String>(
                    value: selectedBedId,
                    decoration: const InputDecoration(labelText: 'Target Bed', isDense: true),
                    items: availBeds
                        .map((b) => DropdownMenuItem(
                              value: b['id'].toString(),
                              child: Text('${b['wardLabel']} · ${b['bedNumber']}'),
                            ))
                        .toList(),
                    onChanged: (v) => setM(() => selectedBedId = v),
                  ),
                const SizedBox(height: 10),
                if (_staff.isNotEmpty)
                  DropdownButtonFormField<String>(
                    value: selectedDoctorId.isNotEmpty ? selectedDoctorId : null,
                    decoration: const InputDecoration(labelText: 'Admitting Doctor', isDense: true),
                    items: _staff
                        .map((s) => DropdownMenuItem(
                              value: (s['userId'] ?? s['id']).toString(),
                              child: Text('${s['employeeCode'] ?? 'STAFF'} — ${s['designation'] ?? 'Physician'}'),
                            ))
                        .toList(),
                    onChanged: (v) => setM(() => selectedDoctorId = v ?? selectedDoctorId),
                  ),
                const SizedBox(height: 10),
                DropdownButtonFormField<String>(
                  value: admissionType,
                  decoration: const InputDecoration(labelText: 'Admission Type', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'ELECTIVE', child: Text('ELECTIVE')),
                    DropdownMenuItem(value: 'EMERGENCY', child: Text('EMERGENCY')),
                    DropdownMenuItem(value: 'MATERNITY', child: Text('MATERNITY')),
                    DropdownMenuItem(value: 'DAYCARE', child: Text('DAYCARE')),
                  ],
                  onChanged: (v) => setM(() => admissionType = v ?? 'ELECTIVE'),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: diagCtrl,
                  maxLines: 2,
                  decoration: const InputDecoration(
                    labelText: 'Admitting Diagnosis *',
                    hintText: 'e.g., Community-acquired pneumonia',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    if (selectedBedId == null || diagCtrl.text.trim().isEmpty) {
                      showErpSnack(ctx, 'Bed and admitting diagnosis are required.', isError: true);
                      return;
                    }
                    try {
                      final res = await ref.read(erpApiServiceProvider).admitPatient({
                        'patientId': patient.id,
                        'bedId': selectedBedId,
                        'admittingDoctorId': selectedDoctorId,
                        'admissionType': admissionType,
                        'admittingDiagnosis': diagCtrl.text.trim(),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(context, 'Admitted: ${res['admissionNumber'] ?? 'OK'}');
                        _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, 'Admission failed: $e', isError: true);
                    }
                  },
                  child: const Text('Confirm IPD Admission'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    diagCtrl.dispose();
  }

  Future<void> _openTransferDialog(Map<String, dynamic> admission) async {
    final availBeds = _availableBeds();
    if (availBeds.isEmpty) {
      showErpSnack(context, 'No available beds for transfer.', isError: true);
      return;
    }
    String targetBedId = availBeds.first['id'].toString();
    final reasonCtrl = TextEditingController(text: 'Clinical acuity transfer');

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Transfer ${admission['admissionNumber']}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                value: targetBedId,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'New Available Bed', isDense: true),
                items: availBeds
                    .map((b) => DropdownMenuItem(
                          value: b['id'].toString(),
                          child: Text('${b['wardLabel']} · ${b['bedNumber']}'),
                        ))
                    .toList(),
                onChanged: (v) => setD(() => targetBedId = v ?? targetBedId),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: reasonCtrl,
                decoration: const InputDecoration(labelText: 'Transfer Reason', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                try {
                  await ref.read(erpApiServiceProvider).transferIpdBed(
                        admission['id'].toString(),
                        targetBedId,
                        reasonCtrl.text.trim().isEmpty ? 'Clinical transfer' : reasonCtrl.text.trim(),
                      );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Bed transfer completed.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Transfer failed: $e', isError: true);
                }
              },
              child: const Text('Transfer'),
            ),
          ],
        ),
      ),
    );
    reasonCtrl.dispose();
  }

  Future<void> _openMarDialog(Map<String, dynamic> admission) async {
    final medCtrl = TextEditingController();
    final doseCtrl = TextEditingController(text: '500mg');
    final notesCtrl = TextEditingController();
    String route = 'ORAL';
    String status = 'GIVEN';

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Chart eMAR — ${admission['admissionNumber']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextField(
                  controller: medCtrl,
                  decoration: const InputDecoration(labelText: 'Medication Name *', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: doseCtrl,
                  decoration: const InputDecoration(labelText: 'Dosage *', isDense: true),
                ),
                const SizedBox(height: 8),
                DropdownButtonFormField<String>(
                  value: route,
                  decoration: const InputDecoration(labelText: 'Route', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'ORAL', child: Text('ORAL')),
                    DropdownMenuItem(value: 'IV', child: Text('IV')),
                    DropdownMenuItem(value: 'IM', child: Text('IM')),
                    DropdownMenuItem(value: 'SC', child: Text('SC')),
                    DropdownMenuItem(value: 'TOPICAL', child: Text('TOPICAL')),
                  ],
                  onChanged: (v) => setD(() => route = v ?? 'ORAL'),
                ),
                const SizedBox(height: 8),
                DropdownButtonFormField<String>(
                  value: status,
                  decoration: const InputDecoration(labelText: 'Administration Status', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'GIVEN', child: Text('GIVEN')),
                    DropdownMenuItem(value: 'HELD', child: Text('HELD')),
                    DropdownMenuItem(value: 'REFUSED', child: Text('REFUSED')),
                    DropdownMenuItem(value: 'MISSED', child: Text('MISSED')),
                  ],
                  onChanged: (v) => setD(() => status = v ?? 'GIVEN'),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: notesCtrl,
                  decoration: const InputDecoration(labelText: 'Clinical Notes', isDense: true),
                ),
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (medCtrl.text.trim().isEmpty || doseCtrl.text.trim().isEmpty) return;
                try {
                  await ref.read(erpApiServiceProvider).recordIpdMar(
                    admission['id'].toString(),
                    {
                      'medicationName': medCtrl.text.trim(),
                      'dosage': doseCtrl.text.trim(),
                      'route': route,
                      'status': status,
                      'clinicalNotes': notesCtrl.text.trim().isEmpty ? null : notesCtrl.text.trim(),
                    },
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'eMAR entry recorded.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'eMAR failed: $e', isError: true);
                }
              },
              child: const Text('Record eMAR'),
            ),
          ],
        ),
      ),
    );
    medCtrl.dispose();
    doseCtrl.dispose();
    notesCtrl.dispose();
  }

  Future<void> _openNursingNoteDialog(Map<String, dynamic> admission) async {
    String shift = 'MORNING';
    String category = 'ASSESSMENT';
    final noteCtrl = TextEditingController();

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Nursing Note — ${admission['admissionNumber']}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                value: shift,
                decoration: const InputDecoration(labelText: 'Shift', isDense: true),
                items: const [
                  DropdownMenuItem(value: 'MORNING', child: Text('MORNING')),
                  DropdownMenuItem(value: 'EVENING', child: Text('EVENING')),
                  DropdownMenuItem(value: 'NIGHT', child: Text('NIGHT')),
                ],
                onChanged: (v) => setD(() => shift = v ?? 'MORNING'),
              ),
              const SizedBox(height: 8),
              DropdownButtonFormField<String>(
                value: category,
                decoration: const InputDecoration(labelText: 'Category', isDense: true),
                items: const [
                  DropdownMenuItem(value: 'ASSESSMENT', child: Text('ASSESSMENT')),
                  DropdownMenuItem(value: 'VITALS', child: Text('VITALS')),
                  DropdownMenuItem(value: 'MEDICATION', child: Text('MEDICATION')),
                  DropdownMenuItem(value: 'HANDOVER', child: Text('HANDOVER')),
                  DropdownMenuItem(value: 'OBSERVATION', child: Text('OBSERVATION')),
                ],
                onChanged: (v) => setD(() => category = v ?? 'ASSESSMENT'),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: noteCtrl,
                maxLines: 3,
                decoration: const InputDecoration(labelText: 'Nursing Note *', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (noteCtrl.text.trim().length < 2) return;
                try {
                  await ref.read(erpApiServiceProvider).addIpdNursingNote(
                    admission['id'].toString(),
                    {
                      'shift': shift,
                      'category': category,
                      'noteText': noteCtrl.text.trim(),
                    },
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Nursing note added.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Note failed: $e', isError: true);
                }
              },
              child: const Text('Save Note'),
            ),
          ],
        ),
      ),
    );
    noteCtrl.dispose();
  }

  Future<void> _openDischargeDialog(Map<String, dynamic> admission) async {
    String disposition = 'HOME';
    final diagCtrl = TextEditingController(text: (admission['admittingDiagnosis'] ?? '').toString());
    final courseCtrl = TextEditingController();
    final medsCtrl = TextEditingController();
    final followCtrl = TextEditingController();

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Discharge ${admission['admissionNumber']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                DropdownButtonFormField<String>(
                  value: disposition,
                  decoration: const InputDecoration(labelText: 'Disposition', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'HOME', child: Text('HOME')),
                    DropdownMenuItem(value: 'TRANSFERRED', child: Text('TRANSFERRED')),
                    DropdownMenuItem(value: 'LAMA', child: Text('LAMA (Against Medical Advice)')),
                    DropdownMenuItem(value: 'DECEASED', child: Text('DECEASED')),
                  ],
                  onChanged: (v) => setD(() => disposition = v ?? 'HOME'),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: diagCtrl,
                  decoration: const InputDecoration(labelText: 'Final Diagnosis *', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: courseCtrl,
                  maxLines: 3,
                  decoration: const InputDecoration(labelText: 'Hospital Course Summary *', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: medsCtrl,
                  decoration: const InputDecoration(labelText: 'Discharge Medications', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: followCtrl,
                  decoration: const InputDecoration(labelText: 'Follow-Up Instructions', isDense: true),
                ),
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (diagCtrl.text.trim().isEmpty || courseCtrl.text.trim().length < 5) {
                  showErpSnack(dCtx, 'Final diagnosis and course summary (5+ chars) required.', isError: true);
                  return;
                }
                try {
                  await ref.read(erpApiServiceProvider).dischargeIpdPatient(
                    admission['id'].toString(),
                    {
                      'disposition': disposition,
                      'finalDiagnosis': diagCtrl.text.trim(),
                      'hospitalCourseSummary': courseCtrl.text.trim(),
                      'dischargeMedications': medsCtrl.text.trim().isEmpty ? null : medsCtrl.text.trim(),
                      'followUpInstructions': followCtrl.text.trim().isEmpty ? null : followCtrl.text.trim(),
                    },
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Patient discharged & bed moved to CLEANING.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Discharge failed: $e', isError: true);
                }
              },
              child: const Text('Execute Discharge'),
            ),
          ],
        ),
      ),
    );
    diagCtrl.dispose();
    courseCtrl.dispose();
    medsCtrl.dispose();
    followCtrl.dispose();
  }

  Future<void> _openAdmissionChart(String admissionId) async {
    try {
      final detail = await ref.read(erpApiServiceProvider).getAdmissionById(admissionId);
      if (!mounted) return;
      final marEntries = (detail['marEntries'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];
      final notes = (detail['nursingNotes'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];
      final summary = detail['dischargeSummary'] as Map<String, dynamic>?;

      await showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        useSafeArea: true,
        shape: const RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
        ),
        builder: (ctx) => DraggableScrollableSheet(
          expand: false,
          initialChildSize: 0.72,
          builder: (_, scrollCtrl) => ListView(
            controller: scrollCtrl,
            padding: const EdgeInsets.all(16),
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      '${detail['admissionNumber']} — Chart',
                      style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                    ),
                  ),
                  ErpStatusChip(status: (detail['status'] ?? 'ADMITTED').toString()),
                ],
              ),
              const SizedBox(height: 6),
              Text(
                'Ward: ${detail['currentWardName'] ?? '-'} · Bed: ${detail['currentBedNumber'] ?? '-'} · ${detail['admittingDiagnosis'] ?? ''}',
                style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
              ),
              const Divider(height: 22),
              Text('eMAR Administrations (${marEntries.length})', style: const TextStyle(fontWeight: FontWeight.w800)),
              const SizedBox(height: 6),
              if (marEntries.isEmpty)
                const Text('No eMAR entries recorded yet.', style: TextStyle(fontSize: 12, color: AppColors.textSecondary))
              else
                ...marEntries.map((m) => ListTile(
                      dense: true,
                      contentPadding: EdgeInsets.zero,
                      title: Text('${m['medicationName']} · ${m['dosage']} (${m['route']})'),
                      subtitle: Text((m['clinicalNotes'] ?? m['scheduledTimeUtc'] ?? '').toString()),
                      trailing: ErpStatusChip(status: (m['status'] ?? 'GIVEN').toString()),
                    )),
              const Divider(height: 22),
              Text('Nursing Notes (${notes.length})', style: const TextStyle(fontWeight: FontWeight.w800)),
              const SizedBox(height: 6),
              if (notes.isEmpty)
                const Text('No nursing notes yet.', style: TextStyle(fontSize: 12, color: AppColors.textSecondary))
              else
                ...notes.map((n) => ListTile(
                      dense: true,
                      contentPadding: EdgeInsets.zero,
                      title: Text('${n['shift']} · ${n['category']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                      subtitle: Text((n['noteText'] ?? '').toString()),
                    )),
              if (summary != null) ...[
                const Divider(height: 22),
                const Text('Discharge Summary', style: TextStyle(fontWeight: FontWeight.w800)),
                const SizedBox(height: 6),
                Text('Disposition: ${summary['disposition']}'),
                Text('Final Diagnosis: ${summary['finalDiagnosis']}'),
                Text('Course: ${summary['hospitalCourseSummary']}'),
                if (summary['dischargeMedications'] != null)
                  Text('Medications: ${summary['dischargeMedications']}'),
              ],
            ],
          ),
        ),
      );
    } catch (e) {
      if (mounted) showErpSnack(context, 'Failed to load admission chart: $e', isError: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    int total = 0;
    int occupied = 0;
    int available = 0;
    int cleaning = 0;
    for (final c in _census) {
      total += (c['totalBeds'] as num?)?.toInt() ?? 0;
      occupied += (c['occupiedBeds'] as num?)?.toInt() ?? 0;
      available += (c['availableBeds'] as num?)?.toInt() ?? 0;
      cleaning += (c['cleaningBeds'] as num?)?.toInt() ?? 0;
    }

    return Scaffold(
      appBar: AppBar(
        title: const Text('IPD Bed Census & eMAR'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
        bottom: TabBar(
          controller: _tabController,
          tabs: const [
            Tab(icon: Icon(Icons.bed_outlined), text: 'Ward & Bed Map'),
            Tab(icon: Icon(Icons.assignment_ind_outlined), text: 'Admissions'),
          ],
        ),
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => _openAdmitModal(),
        icon: const Icon(Icons.person_add_alt_1_rounded),
        label: const Text('Admit'),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: ErpBranchSwitcherBar(onBranchChanged: _loadAll),
          ),
          if (_loading)
            const LinearProgressIndicator(minHeight: 2)
          else
            SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
              child: Row(
                children: [
                  ErpKpiCard(
                    label: 'Total Beds',
                    value: '$total',
                    icon: Icons.hotel_outlined,
                    color: AppColors.primary,
                  ),
                  const SizedBox(width: 10),
                  ErpKpiCard(
                    label: 'Occupied',
                    value: '$occupied',
                    icon: Icons.person_pin_circle_outlined,
                    color: AppColors.error,
                  ),
                  const SizedBox(width: 10),
                  ErpKpiCard(
                    label: 'Available',
                    value: '$available',
                    icon: Icons.check_circle_outline,
                    color: AppColors.success,
                  ),
                  const SizedBox(width: 10),
                  ErpKpiCard(
                    label: 'Cleaning',
                    value: '$cleaning',
                    icon: Icons.cleaning_services_outlined,
                    color: AppColors.warning,
                  ),
                ],
              ),
            ),
          Expanded(
            child: TabBarView(
              controller: _tabController,
              children: [
                _buildWardMapTab(),
                _buildAdmissionsTab(),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildWardMapTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_wards.isEmpty) {
      return const ErpEmptyState(
        icon: Icons.bed_outlined,
        message: 'No active IPD wards found for this branch.',
      );
    }
    return RefreshIndicator(
      onRefresh: _loadAll,
      child: ListView.builder(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 84),
        itemCount: _wards.length,
        itemBuilder: (context, idx) {
          final ward = _wards[idx];
          final beds = (ward['beds'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];
          return Card(
            margin: const EdgeInsets.only(bottom: 14),
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          '${ward['code']} — ${ward['name']}',
                          style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w800),
                        ),
                      ),
                      ErpStatusChip(status: (ward['wardType'] ?? 'GENERAL').toString()),
                    ],
                  ),
                  const SizedBox(height: 4),
                  Text(
                    'Floor: ${ward['floorLabel'] ?? '-'} · Daily Rate: \$${ward['defaultDailyRate'] ?? 0} · ${beds.length} beds',
                    style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                  ),
                  const SizedBox(height: 12),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: beds.map((b) {
                      final st = (b['status'] ?? 'AVAILABLE').toString().toUpperCase();
                      final color = _bedColor(st);
                      return InkWell(
                        onTap: () => _onTapBed(ward, b),
                        borderRadius: BorderRadius.circular(12),
                        child: Container(
                          width: 100,
                          padding: const EdgeInsets.all(10),
                          decoration: BoxDecoration(
                            color: color.withValues(alpha: 0.12),
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(color: color.withValues(alpha: 0.4)),
                          ),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Icon(Icons.bed_rounded, size: 15, color: color),
                                  const SizedBox(width: 4),
                                  Expanded(
                                    child: Text(
                                      (b['bedNumber'] ?? '-').toString(),
                                      overflow: TextOverflow.ellipsis,
                                      style: TextStyle(fontWeight: FontWeight.w800, fontSize: 12, color: color),
                                    ),
                                  ),
                                ],
                              ),
                              const SizedBox(height: 4),
                              Text(
                                st,
                                style: TextStyle(fontSize: 10, fontWeight: FontWeight.w700, color: color),
                              ),
                            ],
                          ),
                        ),
                      );
                    }).toList(),
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
  }

  Widget _buildAdmissionsTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_admissions.isEmpty) {
      return const ErpEmptyState(
        icon: Icons.assignment_ind_outlined,
        message: 'No IPD admissions yet. Tap "Admit" or tap an AVAILABLE bed.',
      );
    }
    return RefreshIndicator(
      onRefresh: _loadAll,
      child: ListView.builder(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 84),
        itemCount: _admissions.length,
        itemBuilder: (context, idx) {
          final adm = _admissions[idx];
          final status = (adm['status'] ?? 'ADMITTED').toString().toUpperCase();
          final isActive = status == 'ADMITTED';

          return Card(
            margin: const EdgeInsets.only(bottom: 12),
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          '${adm['admissionNumber'] ?? 'ADM'} · ${adm['currentWardName'] ?? 'Ward'} / ${adm['currentBedNumber'] ?? '-'}',
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14),
                        ),
                      ),
                      ErpStatusChip(status: status),
                    ],
                  ),
                  const SizedBox(height: 4),
                  Text(
                    'Type: ${adm['admissionType'] ?? 'ELECTIVE'} · Dx: ${adm['admittingDiagnosis'] ?? '-'}',
                    style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                  ),
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      OutlinedButton.icon(
                        onPressed: () => _openAdmissionChart(adm['id'].toString()),
                        icon: const Icon(Icons.folder_open_rounded, size: 16),
                        label: const Text('Chart'),
                      ),
                      if (isActive) ...[
                        OutlinedButton.icon(
                          onPressed: () => _openTransferDialog(adm),
                          icon: const Icon(Icons.swap_horiz_rounded, size: 16),
                          label: const Text('Transfer'),
                        ),
                        OutlinedButton.icon(
                          onPressed: () => _openMarDialog(adm),
                          icon: const Icon(Icons.medication_liquid_rounded, size: 16),
                          label: const Text('eMAR'),
                        ),
                        OutlinedButton.icon(
                          onPressed: () => _openNursingNoteDialog(adm),
                          icon: const Icon(Icons.note_add_outlined, size: 16),
                          label: const Text('Note'),
                        ),
                        FilledButton.tonalIcon(
                          onPressed: () => _openDischargeDialog(adm),
                          icon: const Icon(Icons.exit_to_app_rounded, size: 16),
                          label: const Text('Discharge'),
                        ),
                      ],
                    ],
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
  }
}
