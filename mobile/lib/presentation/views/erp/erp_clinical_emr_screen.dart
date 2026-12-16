import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpClinicalEmrScreen extends ConsumerStatefulWidget {
  const ErpClinicalEmrScreen({super.key});

  @override
  ConsumerState<ErpClinicalEmrScreen> createState() => _ErpClinicalEmrScreenState();
}

class _ErpClinicalEmrScreenState extends ConsumerState<ErpClinicalEmrScreen> {
  List<Map<String, dynamic>> _encounters = const [];
  List<Map<String, dynamic>> _departments = const [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    Future.microtask(_load);
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final branchId = ref.read(erpContextProvider).activeBranchId;
      final encs = await api.getEncounters(pageSize: 30);
      List<Map<String, dynamic>> depts = const [];
      if (branchId != null) {
        depts = await api.getDepartments(branchId).catchError((_) => <Map<String, dynamic>>[]);
      }
      if (!mounted) return;
      setState(() {
        _encounters = encs;
        _departments = depts;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'Failed to load encounters: $e', isError: true);
    }
  }

  Future<void> _openNewEncounter() async {
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    String encType = 'OPD';
    String? deptId = _departments.isNotEmpty ? _departments.first['id'].toString() : null;

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Open Encounter — ${patient.fullName}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                value: encType,
                decoration: const InputDecoration(labelText: 'Encounter Type', isDense: true),
                items: const ['OPD', 'IPD', 'ER', 'DAYCARE']
                    .map((t) => DropdownMenuItem(value: t, child: Text(t)))
                    .toList(),
                onChanged: (v) => setD(() => encType = v ?? 'OPD'),
              ),
              if (_departments.isNotEmpty) ...[
                const SizedBox(height: 10),
                DropdownButtonFormField<String>(
                  value: deptId,
                  decoration: const InputDecoration(labelText: 'Department', isDense: true),
                  items: _departments
                      .map((d) => DropdownMenuItem(value: d['id'].toString(), child: Text('${d['name']}')))
                      .toList(),
                  onChanged: (v) => setD(() => deptId = v),
                ),
              ],
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                final user = ref.read(currentUserProvider);
                try {
                  final created = await ref.read(erpApiServiceProvider).openEncounter({
                    'branchId': ref.read(erpContextProvider).activeBranchId,
                    'patientId': patient.id,
                    'departmentId': deptId ?? '01900000-0000-7000-8000-000000000100',
                    'attendingDoctorId': user?.id ?? '01900000-0000-7000-8000-000000000001',
                    'encounterType': encType,
                  });
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Opened ${created['encounterNumber'] ?? 'Encounter'}');
                    await _load();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, '$e', isError: true);
                }
              },
              child: const Text('Create'),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _openEncounterChart(String encounterId) async {
    final api = ref.read(erpApiServiceProvider);
    Map<String, dynamic> detail = await api.getEncounterById(encounterId);
    if (!mounted) return;

    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setS) {
          final enc = (detail['encounter'] as Map<String, dynamic>?) ?? const {};
          final vitals = ((detail['vitals'] as List?) ?? const []).cast<Map<String, dynamic>>();
          final notes = ((detail['notes'] as List?) ?? const []).cast<Map<String, dynamic>>();
          final diags = ((detail['diagnoses'] as List?) ?? const []).cast<Map<String, dynamic>>();
          final rxs = ((detail['prescriptions'] as List?) ?? const []).cast<Map<String, dynamic>>();

          Future<void> reloadDetail() async {
            final fresh = await api.getEncounterById(encounterId);
            if (ctx.mounted) setS(() => detail = fresh);
          }

          return DefaultTabController(
            length: 4,
            child: SizedBox(
              height: MediaQuery.of(ctx).size.height * 0.82,
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        Text(
                          '${enc['encounterNumber']} (${enc['encounterType']})',
                          style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w900),
                        ),
                        ErpStatusChip(status: (enc['status'] ?? 'OPEN').toString()),
                      ],
                    ),
                    const SizedBox(height: 8),
                    TabBar(
                      isScrollable: true,
                      tabs: [
                        Tab(text: 'SOAP (${notes.length})'),
                        Tab(text: 'Vitals (${vitals.length})'),
                        Tab(text: 'ICD-10 (${diags.length})'),
                        Tab(text: 'e-Rx (${rxs.length})'),
                      ],
                    ),
                    Expanded(
                      child: TabBarView(
                        children: [
                          // SOAP Notes
                          Column(
                            children: [
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showSoapNoteDialog(ctx, encounterId);
                                    await reloadDetail();
                                  },
                                  icon: const Icon(Icons.note_add_outlined, size: 16),
                                  label: const Text('New SOAP Note'),
                                ),
                              ),
                              Expanded(
                                child: notes.isEmpty
                                    ? const ErpEmptyState(icon: Icons.notes, message: 'No SOAP notes charted.')
                                    : ListView.builder(
                                        itemCount: notes.length,
                                        itemBuilder: (_, i) {
                                          final n = notes[i];
                                          final isSigned = n['isSigned'] == true;
                                          return Card(
                                            child: Padding(
                                              padding: const EdgeInsets.all(12),
                                              child: Column(
                                                crossAxisAlignment: CrossAxisAlignment.start,
                                                children: [
                                                  Row(
                                                    mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                                    children: [
                                                      Text(
                                                        '${n['noteType'] ?? 'SOAP'}',
                                                        style: const TextStyle(fontWeight: FontWeight.w800),
                                                      ),
                                                      ErpStatusChip(status: isSigned ? 'SIGNED' : 'DRAFT'),
                                                    ],
                                                  ),
                                                  const SizedBox(height: 6),
                                                  Text('S: ${n['subjective'] ?? '—'}', style: const TextStyle(fontSize: 12)),
                                                  Text('O: ${n['objective'] ?? '—'}', style: const TextStyle(fontSize: 12)),
                                                  Text('A: ${n['assessment'] ?? '—'}', style: const TextStyle(fontSize: 12)),
                                                  Text('P: ${n['plan'] ?? '—'}', style: const TextStyle(fontSize: 12)),
                                                  const SizedBox(height: 8),
                                                  if (!isSigned)
                                                    FilledButton.tonal(
                                                      onPressed: () async {
                                                        await api.signClinicalNote(
                                                          n['id'].toString(),
                                                          staffId: ref.read(currentUserProvider)?.id,
                                                        );
                                                        await reloadDetail();
                                                      },
                                                      child: const Text('Sign & Lock'),
                                                    ),
                                                ],
                                              ),
                                            ),
                                          );
                                        },
                                      ),
                              ),
                            ],
                          ),
                          // Vitals
                          Column(
                            children: [
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showVitalsDialog(ctx, encounterId);
                                    await reloadDetail();
                                  },
                                  icon: const Icon(Icons.monitor_heart_outlined, size: 16),
                                  label: const Text('Record Vitals'),
                                ),
                              ),
                              Expanded(
                                child: vitals.isEmpty
                                    ? const ErpEmptyState(icon: Icons.favorite_border, message: 'No vitals charted.')
                                    : ListView.builder(
                                        itemCount: vitals.length,
                                        itemBuilder: (_, i) {
                                          final v = vitals[i];
                                          return ListTile(
                                            dense: true,
                                            title: Text(
                                              'BP ${v['bpSystolic'] ?? '-'}/${v['bpDiastolic'] ?? '-'} · HR ${v['heartRateBpm'] ?? '-'} bpm',
                                              style: const TextStyle(fontWeight: FontWeight.w700),
                                            ),
                                            subtitle: Text(
                                              'BMI ${v['bmi'] ?? '-'} · Temp ${v['tempC'] ?? '-'}°C · SpO2 ${v['spo2Pct'] ?? '-'}%',
                                            ),
                                          );
                                        },
                                      ),
                              ),
                            ],
                          ),
                          // ICD-10 Diagnoses
                          Column(
                            children: [
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showIcd10Dialog(ctx, encounterId);
                                    await reloadDetail();
                                  },
                                  icon: const Icon(Icons.medical_services_outlined, size: 16),
                                  label: const Text('Assign ICD-10'),
                                ),
                              ),
                              Expanded(
                                child: diags.isEmpty
                                    ? const ErpEmptyState(icon: Icons.category_outlined, message: 'No ICD-10 codes assigned.')
                                    : ListView.builder(
                                        itemCount: diags.length,
                                        itemBuilder: (_, i) {
                                          final d = diags[i];
                                          return ListTile(
                                            dense: true,
                                            title: Text('${d['icd10Code']} — ${d['icd10Description'] ?? ''}'),
                                            trailing: ErpStatusChip(status: (d['diagnosisType'] ?? 'PRIMARY').toString()),
                                          );
                                        },
                                      ),
                              ),
                            ],
                          ),
                          // e-Rx
                          Column(
                            children: [
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showIssueRxDialog(ctx, encounterId);
                                    await reloadDetail();
                                  },
                                  icon: const Icon(Icons.medication_outlined, size: 16),
                                  label: const Text('Issue e-Rx'),
                                ),
                              ),
                              Expanded(
                                child: rxs.isEmpty
                                    ? const ErpEmptyState(icon: Icons.medication_outlined, message: 'No e-Rx issued yet.')
                                    : ListView.builder(
                                        itemCount: rxs.length,
                                        itemBuilder: (_, i) {
                                          final rx = rxs[i];
                                          final items = ((rx['items'] as List?) ?? const []).cast<Map<String, dynamic>>();
                                          return ListTile(
                                            dense: true,
                                            title: Text('${rx['prescriptionNumber']}', style: const TextStyle(fontWeight: FontWeight.w800)),
                                            subtitle: Text(
                                              items.map((x) => '${x['medicationName']} ${x['dosage']} ${x['frequency']}').join(', '),
                                            ),
                                            trailing: ErpStatusChip(status: (rx['status'] ?? 'ISSUED').toString()),
                                          );
                                        },
                                      ),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
          );
        },
      ),
    );
  }

  Future<void> _showSoapNoteDialog(BuildContext ctx, String encounterId) async {
    final sCtrl = TextEditingController();
    final oCtrl = TextEditingController();
    final aCtrl = TextEditingController();
    final pCtrl = TextEditingController();
    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => AlertDialog(
        title: const Text('New SOAP Note'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(controller: sCtrl, decoration: const InputDecoration(labelText: 'Subjective', isDense: true)),
              TextField(controller: oCtrl, decoration: const InputDecoration(labelText: 'Objective', isDense: true)),
              TextField(controller: aCtrl, decoration: const InputDecoration(labelText: 'Assessment', isDense: true)),
              TextField(controller: pCtrl, decoration: const InputDecoration(labelText: 'Plan', isDense: true)),
            ],
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
          FilledButton(
            onPressed: () async {
              await ref.read(erpApiServiceProvider).createClinicalNote(encounterId, {
                'noteType': 'SOAP',
                'subjective': sCtrl.text.trim(),
                'objective': oCtrl.text.trim(),
                'assessment': aCtrl.text.trim(),
                'plan': pCtrl.text.trim(),
              });
              if (dCtx.mounted) Navigator.pop(dCtx);
            },
            child: const Text('Save Draft'),
          ),
        ],
      ),
    );
    sCtrl.dispose();
    oCtrl.dispose();
    aCtrl.dispose();
    pCtrl.dispose();
  }

  Future<void> _showVitalsDialog(BuildContext ctx, String encounterId) async {
    final hCtrl = TextEditingController(text: '172');
    final wCtrl = TextEditingController(text: '70');
    final tempCtrl = TextEditingController(text: '37.0');
    final hrCtrl = TextEditingController(text: '76');
    final sysCtrl = TextEditingController(text: '120');
    final diaCtrl = TextEditingController(text: '80');
    final spo2Ctrl = TextEditingController(text: '98');
    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => AlertDialog(
        title: const Text('Record Vitals (Auto BMI)'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Row(children: [
                Expanded(child: TextField(controller: hCtrl, decoration: const InputDecoration(labelText: 'Height cm', isDense: true))),
                const SizedBox(width: 8),
                Expanded(child: TextField(controller: wCtrl, decoration: const InputDecoration(labelText: 'Weight kg', isDense: true))),
              ]),
              Row(children: [
                Expanded(child: TextField(controller: sysCtrl, decoration: const InputDecoration(labelText: 'BP Sys', isDense: true))),
                const SizedBox(width: 8),
                Expanded(child: TextField(controller: diaCtrl, decoration: const InputDecoration(labelText: 'BP Dia', isDense: true))),
              ]),
              Row(children: [
                Expanded(child: TextField(controller: hrCtrl, decoration: const InputDecoration(labelText: 'HR bpm', isDense: true))),
                const SizedBox(width: 8),
                Expanded(child: TextField(controller: tempCtrl, decoration: const InputDecoration(labelText: 'Temp °C', isDense: true))),
              ]),
              TextField(controller: spo2Ctrl, decoration: const InputDecoration(labelText: 'SpO2 %', isDense: true)),
            ],
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
          FilledButton(
            onPressed: () async {
              await ref.read(erpApiServiceProvider).recordVitals(encounterId, {
                'heightCm': double.tryParse(hCtrl.text),
                'weightKg': double.tryParse(wCtrl.text),
                'tempC': double.tryParse(tempCtrl.text),
                'heartRateBpm': int.tryParse(hrCtrl.text),
                'bpSystolic': int.tryParse(sysCtrl.text),
                'bpDiastolic': int.tryParse(diaCtrl.text),
                'spo2Pct': double.tryParse(spo2Ctrl.text),
              });
              if (dCtx.mounted) Navigator.pop(dCtx);
            },
            child: const Text('Save Vitals'),
          ),
        ],
      ),
    );
    hCtrl.dispose();
    wCtrl.dispose();
    tempCtrl.dispose();
    hrCtrl.dispose();
    sysCtrl.dispose();
    diaCtrl.dispose();
    spo2Ctrl.dispose();
  }

  Future<void> _showIcd10Dialog(BuildContext ctx, String encounterId) async {
    final qCtrl = TextEditingController(text: 'J06');
    List<Map<String, dynamic>> hits = await ref.read(erpApiServiceProvider).searchIcd10('J06');
    if (!ctx.mounted) return;
    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: const Text('Search & Assign ICD-10'),
          content: SizedBox(
            width: double.maxFinite,
            height: 280,
            child: Column(
              children: [
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: qCtrl,
                        decoration: const InputDecoration(hintText: 'Code or description...', isDense: true),
                      ),
                    ),
                    IconButton(
                      icon: const Icon(Icons.search),
                      onPressed: () async {
                        final r = await ref.read(erpApiServiceProvider).searchIcd10(qCtrl.text.trim());
                        setD(() => hits = r);
                      },
                    ),
                  ],
                ),
                Expanded(
                  child: ListView.builder(
                    itemCount: hits.length,
                    itemBuilder: (_, i) {
                      final c = hits[i];
                      return ListTile(
                        dense: true,
                        title: Text('${c['code']} — ${c['description']}'),
                        onTap: () async {
                          await ref.read(erpApiServiceProvider).addEncounterDiagnosis(encounterId, {
                            'icd10Code': c['code'],
                            'diagnosisType': 'PRIMARY',
                          });
                          if (dCtx.mounted) Navigator.pop(dCtx);
                        },
                      );
                    },
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    qCtrl.dispose();
  }

  Future<void> _showIssueRxDialog(BuildContext ctx, String encounterId) async {
    final medCtrl = TextEditingController(text: 'Paracetamol 500mg');
    final doseCtrl = TextEditingController(text: '500mg');
    final freqCtrl = TextEditingController(text: 'TID');
    final daysCtrl = TextEditingController(text: '5');
    final qtyCtrl = TextEditingController(text: '15');

    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => AlertDialog(
        title: const Text('Issue Electronic Prescription'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(controller: medCtrl, decoration: const InputDecoration(labelText: 'Medication', isDense: true)),
              TextField(controller: doseCtrl, decoration: const InputDecoration(labelText: 'Dosage', isDense: true)),
              TextField(controller: freqCtrl, decoration: const InputDecoration(labelText: 'Frequency', isDense: true)),
              Row(children: [
                Expanded(child: TextField(controller: daysCtrl, decoration: const InputDecoration(labelText: 'Days', isDense: true))),
                const SizedBox(width: 8),
                Expanded(child: TextField(controller: qtyCtrl, decoration: const InputDecoration(labelText: 'Qty', isDense: true))),
              ]),
            ],
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
          FilledButton(
            onPressed: () async {
              final res = await ref.read(erpApiServiceProvider).issueClinicalPrescription({
                'branchId': ref.read(erpContextProvider).activeBranchId,
                'encounterId': encounterId,
                'prescribingDoctorId': ref.read(currentUserProvider)?.id,
                'items': [
                  {
                    'medicationName': medCtrl.text.trim(),
                    'dosage': doseCtrl.text.trim(),
                    'route': 'ORAL',
                    'frequency': freqCtrl.text.trim(),
                    'durationDays': int.tryParse(daysCtrl.text) ?? 5,
                    'quantityPrescribed': int.tryParse(qtyCtrl.text) ?? 10,
                  }
                ],
              });
              final warnings = (res['allergyWarnings'] as List?) ?? const [];
              if (dCtx.mounted) Navigator.pop(dCtx);
              if (mounted) {
                showErpSnack(
                  context,
                  warnings.isNotEmpty
                      ? 'e-Rx issued with ${warnings.length} allergy warning(s)!'
                      : 'e-Rx issued cleanly.',
                  isError: warnings.isNotEmpty,
                );
              }
            },
            child: const Text('Issue e-Rx'),
          ),
        ],
      ),
    );
    medCtrl.dispose();
    doseCtrl.dispose();
    freqCtrl.dispose();
    daysCtrl.dispose();
    qtyCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Clinical EMR Workbench'),
        actions: [IconButton(icon: const Icon(Icons.refresh), onPressed: _load)],
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openNewEncounter,
        icon: const Icon(Icons.add),
        label: const Text('Open Encounter'),
      ),
      body: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          children: [
            ErpBranchSwitcherBar(onBranchChanged: _load),
            const SizedBox(height: 12),
            Expanded(
              child: _loading
                  ? const Center(child: CircularProgressIndicator())
                  : _encounters.isEmpty
                      ? const ErpEmptyState(
                          icon: Icons.assignment_outlined,
                          message: 'No clinical encounters yet. Tap "Open Encounter" to start charting.',
                        )
                      : RefreshIndicator(
                          onRefresh: _load,
                          child: ListView.separated(
                            itemCount: _encounters.length,
                            separatorBuilder: (_, __) => const SizedBox(height: 8),
                            itemBuilder: (_, i) {
                              final enc = _encounters[i];
                              return Card(
                                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                                child: ListTile(
                                  onTap: () => _openEncounterChart(enc['id'].toString()),
                                  leading: CircleAvatar(
                                    backgroundColor: AppColors.secondary.withValues(alpha: 0.14),
                                    child: const Icon(Icons.medical_services_rounded, color: AppColors.secondary),
                                  ),
                                  title: Text(
                                    '${enc['encounterNumber']} (${enc['encounterType']})',
                                    style: const TextStyle(fontWeight: FontWeight.w800),
                                  ),
                                  subtitle: Text('Tap to chart SOAP, Vitals, ICD-10 & e-Rx'),
                                  trailing: ErpStatusChip(status: (enc['status'] ?? 'OPEN').toString()),
                                ),
                              );
                            },
                          ),
                        ),
            ),
          ],
        ),
      ),
    );
  }
}
