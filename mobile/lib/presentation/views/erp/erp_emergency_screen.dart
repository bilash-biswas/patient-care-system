import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpEmergencyScreen extends ConsumerStatefulWidget {
  const ErpEmergencyScreen({super.key});

  @override
  ConsumerState<ErpEmergencyScreen> createState() => _ErpEmergencyScreenState();
}

class _ErpEmergencyScreenState extends ConsumerState<ErpEmergencyScreen> {
  Map<String, dynamic> _board = const {};
  List<Map<String, dynamic>> _visits = const [];
  List<Map<String, dynamic>> _wards = const [];
  List<Map<String, dynamic>> _staff = const [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    Future.microtask(_loadAll);
  }

  Future<void> _loadAll() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final branchId = ref.read(erpContextProvider).activeBranchId;
      final summaryFuture = api.getErTrackingBoardSummary();
      final wardsFuture = api.getIpdWards().catchError((_) => <Map<String, dynamic>>[]);
      final staffFuture = api.getStaff(branchId: branchId).catchError((_) => <Map<String, dynamic>>[]);

      final summary = await summaryFuture;
      final wards = await wardsFuture;
      final staff = await staffFuture;
      final visits = (summary['visits'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];

      if (!mounted) return;
      setState(() {
        _board = summary;
        _visits = visits;
        _wards = wards;
        _staff = staff;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'ER board load error: $e', isError: true);
    }
  }

  List<Map<String, dynamic>> _availableIpdBeds() {
    final beds = <Map<String, dynamic>>[];
    for (final w in _wards) {
      final raw = (w['beds'] as List?)?.whereType<Map<String, dynamic>>() ?? const [];
      for (final b in raw) {
        if ((b['status'] ?? '').toString().toUpperCase() == 'AVAILABLE') {
          beds.add({...b, 'wardLabel': '${w['code']} — ${w['name']}'});
        }
      }
    }
    return beds;
  }

  Future<void> _openRegisterArrivalModal() async {
    bool isUnknown = false;
    PickedMpiPatient? pickedPatient;
    String arrivalMode = 'AMBULANCE';
    final aliasCtrl = TextEditingController(text: 'TRAUMA-UNKNOWN-01');
    final complaintCtrl = TextEditingController();
    final bayCtrl = TextEditingController(text: 'RESUS-1');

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
                const Text(
                  'Register ER Arrival',
                  style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                ),
                const SizedBox(height: 8),
                SwitchListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Unknown / Trauma "John Doe" Arrival'),
                  subtitle: const Text('Register without MPI ID and link identity later'),
                  value: isUnknown,
                  onChanged: (v) => setM(() => isUnknown = v),
                ),
                if (isUnknown)
                  TextField(
                    controller: aliasCtrl,
                    decoration: const InputDecoration(
                      labelText: 'Temporary Alias *',
                      hintText: 'e.g., JOHN-DOE-M-40',
                      isDense: true,
                    ),
                  )
                else
                  OutlinedButton.icon(
                    onPressed: () async {
                      final p = await showErpPatientPicker(ctx, ref);
                      if (p != null) setM(() => pickedPatient = p);
                    },
                    icon: const Icon(Icons.person_search_rounded),
                    label: Text(
                      pickedPatient != null
                          ? '${pickedPatient!.fullName} (${pickedPatient!.mrn})'
                          : 'Select Global MPI Patient *',
                    ),
                  ),
                const SizedBox(height: 10),
                DropdownButtonFormField<String>(
                  value: arrivalMode,
                  decoration: const InputDecoration(labelText: 'Arrival Mode', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'WALK_IN', child: Text('WALK_IN')),
                    DropdownMenuItem(value: 'AMBULANCE', child: Text('AMBULANCE')),
                    DropdownMenuItem(value: 'POLICE', child: Text('POLICE')),
                    DropdownMenuItem(value: 'TRANSFER', child: Text('TRANSFER')),
                    DropdownMenuItem(value: 'AIRLIFT', child: Text('AIRLIFT')),
                  ],
                  onChanged: (v) => setM(() => arrivalMode = v ?? 'AMBULANCE'),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: complaintCtrl,
                  maxLines: 2,
                  decoration: const InputDecoration(
                    labelText: 'Chief Complaint *',
                    hintText: 'e.g., Acute chest pain radiating to left arm',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: bayCtrl,
                  decoration: const InputDecoration(
                    labelText: 'Assigned Bay (optional)',
                    hintText: 'e.g., RESUS-1, BAY-A2',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    if (!isUnknown && pickedPatient == null) {
                      showErpSnack(ctx, 'Select a patient or enable Unknown Arrival.', isError: true);
                      return;
                    }
                    if (complaintCtrl.text.trim().isEmpty) {
                      showErpSnack(ctx, 'Chief complaint is required.', isError: true);
                      return;
                    }
                    try {
                      final res = await ref.read(erpApiServiceProvider).registerErArrival({
                        'patientId': isUnknown ? null : pickedPatient!.id,
                        'temporaryAlias': isUnknown ? aliasCtrl.text.trim() : null,
                        'arrivalMode': arrivalMode,
                        'chiefComplaint': complaintCtrl.text.trim(),
                        'assignedBay': bayCtrl.text.trim().isEmpty ? null : bayCtrl.text.trim(),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(context, 'ER Visit registered: ${res['visitNumber'] ?? 'OK'}');
                        _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, 'Registration failed: $e', isError: true);
                    }
                  },
                  child: const Text('Register ER Arrival'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    aliasCtrl.dispose();
    complaintCtrl.dispose();
    bayCtrl.dispose();
  }

  Future<void> _openTriageDialog(Map<String, dynamic> visit) async {
    int esi = (visit['esiTriageLevel'] as num?)?.toInt() ?? 2;
    final bayCtrl = TextEditingController(text: (visit['assignedBay'] ?? 'BAY-1').toString());
    final hrCtrl = TextEditingController(text: '92');
    final bpSysCtrl = TextEditingController(text: '124');
    final bpDiaCtrl = TextEditingController(text: '78');
    final spo2Ctrl = TextEditingController(text: '98');
    final tempCtrl = TextEditingController(text: '37.1');
    final gcsCtrl = TextEditingController(text: '15');
    final painCtrl = TextEditingController(text: '4');

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('ESI Triage — ${visit['visitNumber']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                DropdownButtonFormField<int>(
                  value: esi,
                  decoration: const InputDecoration(labelText: 'ESI Acuity Level (1–5)', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 1, child: Text('ESI-1 · Resuscitation (Immediate)')),
                    DropdownMenuItem(value: 2, child: Text('ESI-2 · Emergent (High Risk)')),
                    DropdownMenuItem(value: 3, child: Text('ESI-3 · Urgent')),
                    DropdownMenuItem(value: 4, child: Text('ESI-4 · Less Urgent')),
                    DropdownMenuItem(value: 5, child: Text('ESI-5 · Non-Urgent')),
                  ],
                  onChanged: (v) => setD(() => esi = v ?? 2),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: bayCtrl,
                  decoration: const InputDecoration(labelText: 'Assigned Bay', isDense: true),
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: hrCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'HR (bpm)', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: spo2Ctrl,
                        keyboardType: const TextInputType.numberWithOptions(decimal: true),
                        decoration: const InputDecoration(labelText: 'SpO2 (%)', isDense: true),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: bpSysCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'BP Sys', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: bpDiaCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'BP Dia', isDense: true),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: tempCtrl,
                        keyboardType: const TextInputType.numberWithOptions(decimal: true),
                        decoration: const InputDecoration(labelText: 'Temp (°C)', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: gcsCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'GCS (3-15)', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: painCtrl,
                        keyboardType: TextInputType.number,
                        decoration: const InputDecoration(labelText: 'Pain (0-10)', isDense: true),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                try {
                  await ref.read(erpApiServiceProvider).recordErTriage(
                    visit['id'].toString(),
                    {
                      'esiLevel': esi,
                      'chiefComplaint': visit['chiefComplaint'],
                      'assignedBay': bayCtrl.text.trim().isEmpty ? null : bayCtrl.text.trim(),
                      'heartRateBpm': int.tryParse(hrCtrl.text.trim()),
                      'bpSystolic': int.tryParse(bpSysCtrl.text.trim()),
                      'bpDiastolic': int.tryParse(bpDiaCtrl.text.trim()),
                      'spo2Pct': double.tryParse(spo2Ctrl.text.trim()),
                      'tempC': double.tryParse(tempCtrl.text.trim()),
                      'gcsScore': int.tryParse(gcsCtrl.text.trim()),
                      'painScore': int.tryParse(painCtrl.text.trim()),
                    },
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Recorded ESI-$esi triage.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Triage failed: $e', isError: true);
                }
              },
              child: const Text('Save Triage'),
            ),
          ],
        ),
      ),
    );
    bayCtrl.dispose();
    hrCtrl.dispose();
    bpSysCtrl.dispose();
    bpDiaCtrl.dispose();
    spo2Ctrl.dispose();
    tempCtrl.dispose();
    gcsCtrl.dispose();
    painCtrl.dispose();
  }

  Future<void> _linkIdentity(Map<String, dynamic> visit) async {
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;
    try {
      await ref.read(erpApiServiceProvider).identifyErPatient(visit['id'].toString(), patient.id);
      if (mounted) {
        showErpSnack(context, 'Linked ${visit['visitNumber']} to ${patient.fullName} (${patient.mrn})');
        _loadAll();
      }
    } catch (e) {
      if (mounted) showErpSnack(context, 'Identity link failed: $e', isError: true);
    }
  }

  Future<void> _openDispositionDialog(Map<String, dynamic> visit) async {
    final availBeds = _availableIpdBeds();
    String disposition = 'DISCHARGED';
    String? targetBedId = availBeds.isNotEmpty ? availBeds.first['id'].toString() : null;
    String? doctorId = _staff.isNotEmpty
        ? (_staff.first['userId'] ?? _staff.first['id']).toString()
        : ref.read(currentUserProvider)?.id;
    final diagCtrl = TextEditingController(text: (visit['chiefComplaint'] ?? '').toString());

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Disposition — ${visit['visitNumber']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                DropdownButtonFormField<String>(
                  value: disposition,
                  decoration: const InputDecoration(labelText: 'ER Disposition', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'DISCHARGED', child: Text('DISCHARGED')),
                    DropdownMenuItem(value: 'ADMITTED_IPD', child: Text('ADMITTED_IPD (Assign Bed)')),
                    DropdownMenuItem(value: 'TRANSFERRED', child: Text('TRANSFERRED')),
                    DropdownMenuItem(value: 'LAMA', child: Text('LAMA')),
                    DropdownMenuItem(value: 'DECEASED', child: Text('DECEASED')),
                  ],
                  onChanged: (v) => setD(() => disposition = v ?? 'DISCHARGED'),
                ),
                if (disposition == 'ADMITTED_IPD') ...[
                  const SizedBox(height: 10),
                  if (availBeds.isEmpty)
                    const Text(
                      'No available IPD beds in current branch.',
                      style: TextStyle(color: AppColors.error, fontSize: 12),
                    )
                  else
                    DropdownButtonFormField<String>(
                      value: targetBedId,
                      isExpanded: true,
                      decoration: const InputDecoration(labelText: 'Target IPD Bed *', isDense: true),
                      items: availBeds
                          .map((b) => DropdownMenuItem(
                                value: b['id'].toString(),
                                child: Text('${b['wardLabel']} · ${b['bedNumber']}'),
                              ))
                          .toList(),
                      onChanged: (v) => setD(() => targetBedId = v),
                    ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: diagCtrl,
                    decoration: const InputDecoration(labelText: 'Admitting Diagnosis', isDense: true),
                  ),
                ],
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                try {
                  await ref.read(erpApiServiceProvider).executeErDisposition(
                    visit['id'].toString(),
                    {
                      'disposition': disposition,
                      if (disposition == 'ADMITTED_IPD') 'targetBedId': targetBedId,
                      if (disposition == 'ADMITTED_IPD') 'admittingDoctorId': doctorId,
                      if (disposition == 'ADMITTED_IPD') 'admittingDiagnosis': diagCtrl.text.trim(),
                    },
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'ER Disposition executed: $disposition');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Disposition failed: $e', isError: true);
                }
              },
              child: const Text('Execute'),
            ),
          ],
        ),
      ),
    );
    diagCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final totalActive = (_board['totalActive'] as num?)?.toInt() ?? _visits.length;
    final esi1 = (_board['esi1Count'] as num?)?.toInt() ?? 0;
    final esi2 = (_board['esi2Count'] as num?)?.toInt() ?? 0;
    final untriaged = (_board['untriagedCount'] as num?)?.toInt() ?? 0;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Emergency (ER) ESI Board'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openRegisterArrivalModal,
        backgroundColor: AppColors.error,
        foregroundColor: Colors.white,
        icon: const Icon(Icons.emergency_rounded),
        label: const Text('Arrival'),
      ),
      body: RefreshIndicator(
        onRefresh: _loadAll,
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 88),
          children: [
            ErpBranchSwitcherBar(onBranchChanged: _loadAll),
            const SizedBox(height: 12),
            if (_loading)
              const LinearProgressIndicator(minHeight: 3)
            else
              SingleChildScrollView(
                scrollDirection: Axis.horizontal,
                child: Row(
                  children: [
                    ErpKpiCard(
                      label: 'Active ER',
                      value: '$totalActive',
                      icon: Icons.local_hospital_outlined,
                      color: AppColors.primary,
                    ),
                    const SizedBox(width: 10),
                    ErpKpiCard(
                      label: 'ESI-1 Resus',
                      value: '$esi1',
                      icon: Icons.priority_high_rounded,
                      color: AppColors.error,
                    ),
                    const SizedBox(width: 10),
                    ErpKpiCard(
                      label: 'ESI-2 Emergent',
                      value: '$esi2',
                      icon: Icons.warning_amber_rounded,
                      color: AppColors.warning,
                    ),
                    const SizedBox(width: 10),
                    ErpKpiCard(
                      label: 'Untriaged',
                      value: '$untriaged',
                      icon: Icons.hourglass_top_rounded,
                      color: AppColors.info,
                    ),
                  ],
                ),
              ),
            const SizedBox(height: 16),
            if (!_loading && _visits.isEmpty)
              const ErpEmptyState(
                icon: Icons.emergency_outlined,
                message: 'No active patients on the ER tracking board.',
              )
            else
              ..._visits.map((v) {
                final esi = (v['esiTriageLevel'] as num?)?.toInt();
                final esiLabel = esi != null ? 'ESI-$esi' : 'UNTRIAGED';
                final isUnknown = v['isUnknownPatient'] == true || v['patientId'] == null;
                final patientLabel = isUnknown
                    ? 'UNKNOWN · ${v['temporaryAlias'] ?? 'John Doe'}'
                    : 'MPI Patient ${(v['patientId'] ?? '').toString().substring(0, 8)}';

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
                            ErpStatusChip(status: esiLabel),
                            const SizedBox(width: 8),
                            Expanded(
                              child: Text(
                                '${v['visitNumber'] ?? 'ER'} · $patientLabel',
                                style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13),
                                overflow: TextOverflow.ellipsis,
                              ),
                            ),
                            ErpStatusChip(status: (v['status'] ?? 'ARRIVED').toString()),
                          ],
                        ),
                        const SizedBox(height: 6),
                        Text(
                          (v['chiefComplaint'] ?? 'No complaint logged').toString(),
                          style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w600),
                        ),
                        const SizedBox(height: 4),
                        Text(
                          'Mode: ${v['arrivalMode']} · Bay: ${v['assignedBay'] ?? 'Unassigned'} · Wait: ${v['waitMinutes'] ?? 0} min',
                          style: const TextStyle(fontSize: 11, color: AppColors.textSecondary),
                        ),
                        const SizedBox(height: 10),
                        Wrap(
                          spacing: 8,
                          runSpacing: 6,
                          children: [
                            FilledButton.tonalIcon(
                              onPressed: () => _openTriageDialog(v),
                              icon: const Icon(Icons.monitor_heart_outlined, size: 16),
                              label: const Text('ESI Triage'),
                            ),
                            if (isUnknown)
                              OutlinedButton.icon(
                                onPressed: () => _linkIdentity(v),
                                icon: const Icon(Icons.link_rounded, size: 16),
                                label: const Text('Link MPI'),
                              ),
                            OutlinedButton.icon(
                              onPressed: () => _openDispositionDialog(v),
                              icon: const Icon(Icons.exit_to_app_rounded, size: 16),
                              label: const Text('Disposition'),
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                );
              }),
          ],
        ),
      ),
    );
  }
}
