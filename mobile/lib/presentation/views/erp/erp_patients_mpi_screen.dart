import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpPatientsMpiScreen extends ConsumerStatefulWidget {
  const ErpPatientsMpiScreen({super.key});

  @override
  ConsumerState<ErpPatientsMpiScreen> createState() => _ErpPatientsMpiScreenState();
}

class _ErpPatientsMpiScreenState extends ConsumerState<ErpPatientsMpiScreen> {
  final _searchCtrl = TextEditingController();
  final _mrnCtrl = TextEditingController();
  List<Map<String, dynamic>> _patients = const [];
  int _total = 0;
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    Future.microtask(_load);
  }

  @override
  void dispose() {
    _searchCtrl.dispose();
    _mrnCtrl.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final res = await ref
          .read(erpApiServiceProvider)
          .searchPatientsMpi(search: _searchCtrl.text, pageSize: 40);
      if (!mounted) return;
      setState(() {
        _patients = res.items;
        _total = res.totalCount;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'Failed to load MPI: $e', isError: true);
    }
  }

  Future<void> _lookupMrn() async {
    final mrn = _mrnCtrl.text.trim();
    if (mrn.isEmpty) return;
    try {
      final p = await ref.read(erpApiServiceProvider).getPatientMpiByMrn(mrn);
      if (!mounted) return;
      await _openPatientDetailSheet(p);
    } catch (e) {
      if (!mounted) return;
      showErpSnack(context, 'MRN lookup failed: $e', isError: true);
    }
  }

  Future<void> _openRegisterModal() async {
    final firstCtrl = TextEditingController();
    final lastCtrl = TextEditingController();
    final dobCtrl = TextEditingController(text: '1992-05-10');
    final phoneCtrl = TextEditingController();
    final emailCtrl = TextEditingController();
    final nationalIdCtrl = TextEditingController();
    String gender = 'Female';
    String bloodGroup = 'O+';
    String payerType = 'SELF';

    final ok = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setModalState) => Padding(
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
                  'Register Global MPI Patient',
                  style: TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: firstCtrl,
                        decoration: const InputDecoration(labelText: 'First Name *', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: TextField(
                        controller: lastCtrl,
                        decoration: const InputDecoration(labelText: 'Last Name *', isDense: true),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: dobCtrl,
                        decoration: const InputDecoration(labelText: 'DOB (YYYY-MM-DD) *', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: DropdownButtonFormField<String>(
                        value: gender,
                        decoration: const InputDecoration(labelText: 'Gender', isDense: true),
                        items: const ['Female', 'Male', 'Other']
                            .map((g) => DropdownMenuItem(value: g, child: Text(g)))
                            .toList(),
                        onChanged: (v) => setModalState(() => gender = v ?? 'Female'),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<String>(
                        value: bloodGroup,
                        decoration: const InputDecoration(labelText: 'Blood Group', isDense: true),
                        items: const ['O+', 'O-', 'A+', 'A-', 'B+', 'B-', 'AB+', 'AB-']
                            .map((b) => DropdownMenuItem(value: b, child: Text(b)))
                            .toList(),
                        onChanged: (v) => setModalState(() => bloodGroup = v ?? 'O+'),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: DropdownButtonFormField<String>(
                        value: payerType,
                        decoration: const InputDecoration(labelText: 'Payer Type', isDense: true),
                        items: const ['SELF', 'INSURANCE', 'CORPORATE']
                            .map((p) => DropdownMenuItem(value: p, child: Text(p)))
                            .toList(),
                        onChanged: (v) => setModalState(() => payerType = v ?? 'SELF'),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: phoneCtrl,
                  decoration: const InputDecoration(labelText: 'Phone', isDense: true),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: emailCtrl,
                  decoration: const InputDecoration(labelText: 'Email', isDense: true),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: nationalIdCtrl,
                  decoration: const InputDecoration(
                    labelText: 'National ID (AES-256-GCM Encrypted)',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    if (firstCtrl.text.trim().isEmpty || lastCtrl.text.trim().isEmpty) {
                      return;
                    }
                    try {
                      final activeBranchId = ref.read(erpContextProvider).activeBranchId;
                      await ref.read(erpApiServiceProvider).registerPatientMpi({
                        if (activeBranchId != null) 'registeredBranchId': activeBranchId,
                        'firstName': firstCtrl.text.trim(),
                        'lastName': lastCtrl.text.trim(),
                        'dateOfBirth': dobCtrl.text.trim(),
                        'gender': gender,
                        'bloodGroup': bloodGroup,
                        if (phoneCtrl.text.trim().isNotEmpty) 'phone': phoneCtrl.text.trim(),
                        if (emailCtrl.text.trim().isNotEmpty) 'email': emailCtrl.text.trim(),
                        'primaryPayerType': payerType,
                        if (nationalIdCtrl.text.trim().isNotEmpty)
                          'nationalId': nationalIdCtrl.text.trim(),
                      });
                      if (ctx.mounted) Navigator.of(ctx).pop(true);
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, '$e', isError: true);
                    }
                  },
                  child: const Text('Register & Generate Global MRN'),
                ),
              ],
            ),
          ),
        ),
      ),
    );

    firstCtrl.dispose();
    lastCtrl.dispose();
    dobCtrl.dispose();
    phoneCtrl.dispose();
    emailCtrl.dispose();
    nationalIdCtrl.dispose();

    if (ok == true && mounted) {
      showErpSnack(context, 'Patient registered in Global MPI.');
      await _load();
    }
  }

  Future<void> _openPatientDetailSheet(Map<String, dynamic> patient) async {
    final pid = patient['id'].toString();
    final api = ref.read(erpApiServiceProvider);
    List<Map<String, dynamic>> allergies = const [];
    List<Map<String, dynamic>> consents = const [];

    try {
      final res = await Future.wait([
        api.getPatientAllergies(pid),
        api.getPatientConsents(pid),
      ]);
      allergies = res[0];
      consents = res[1];
    } catch (_) {}

    if (!mounted) return;
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setSheetState) {
          Future<void> refreshSub() async {
            final res = await Future.wait([
              api.getPatientAllergies(pid),
              api.getPatientConsents(pid),
            ]);
            if (ctx.mounted) {
              setSheetState(() {
                allergies = res[0];
                consents = res[1];
              });
            }
          }

          return DefaultTabController(
            length: 2,
            child: SizedBox(
              height: MediaQuery.of(ctx).size.height * 0.72,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                '${patient['mrn']}',
                                style: const TextStyle(
                                  color: AppColors.primary,
                                  fontWeight: FontWeight.w900,
                                  fontSize: 12,
                                ),
                              ),
                              Text(
                                '${patient['firstName']} ${patient['lastName']}',
                                style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w900),
                              ),
                              Text(
                                'DOB ${patient['dateOfBirth']} · ${patient['gender']} · Blood ${patient['bloodGroup'] ?? 'N/A'}',
                                style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                              ),
                            ],
                          ),
                        ),
                        ErpStatusChip(status: (patient['primaryPayerType'] ?? 'SELF').toString()),
                      ],
                    ),
                    const SizedBox(height: 12),
                    TabBar(
                      tabs: [
                        Tab(text: 'Allergies (${allergies.length})'),
                        Tab(text: 'Consents (${consents.length})'),
                      ],
                    ),
                    Expanded(
                      child: TabBarView(
                        children: [
                          // Allergies Tab
                          Column(
                            children: [
                              const SizedBox(height: 8),
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showAddAllergyDialog(ctx, pid);
                                    await refreshSub();
                                  },
                                  icon: const Icon(Icons.add_alert, size: 16),
                                  label: const Text('Add Allergy'),
                                ),
                              ),
                              Expanded(
                                child: allergies.isEmpty
                                    ? const ErpEmptyState(
                                        icon: Icons.verified_user_outlined,
                                        message: 'No active allergies recorded (NKDA).',
                                      )
                                    : ListView.builder(
                                        itemCount: allergies.length,
                                        itemBuilder: (_, i) {
                                          final a = allergies[i];
                                          return ListTile(
                                            dense: true,
                                            title: Text(
                                              (a['substanceName'] ?? '').toString(),
                                              style: const TextStyle(fontWeight: FontWeight.w700),
                                            ),
                                            subtitle: Text(
                                              '${a['allergenType']} · ${a['reaction'] ?? 'No reaction noted'}',
                                            ),
                                            trailing: Row(
                                              mainAxisSize: MainAxisSize.min,
                                              children: [
                                                ErpStatusChip(status: (a['severity'] ?? 'MODERATE').toString()),
                                                IconButton(
                                                  icon: const Icon(Icons.delete_outline, color: AppColors.error, size: 18),
                                                  onPressed: () async {
                                                    await api.removePatientAllergy(pid, a['id'].toString());
                                                    await refreshSub();
                                                  },
                                                ),
                                              ],
                                            ),
                                          );
                                        },
                                      ),
                              ),
                            ],
                          ),
                          // Consents Tab
                          Column(
                            children: [
                              const SizedBox(height: 8),
                              Align(
                                alignment: Alignment.centerRight,
                                child: TextButton.icon(
                                  onPressed: () async {
                                    await _showRecordConsentDialog(
                                      ctx,
                                      pid,
                                      '${patient['firstName']} ${patient['lastName']}',
                                    );
                                    await refreshSub();
                                  },
                                  icon: const Icon(Icons.fact_check_outlined, size: 16),
                                  label: const Text('Record Consent'),
                                ),
                              ),
                              Expanded(
                                child: consents.isEmpty
                                    ? const ErpEmptyState(
                                        icon: Icons.description_outlined,
                                        message: 'No signed consents recorded yet.',
                                      )
                                    : ListView.builder(
                                        itemCount: consents.length,
                                        itemBuilder: (_, i) {
                                          final c = consents[i];
                                          return ListTile(
                                            dense: true,
                                            title: Text(
                                              (c['consentType'] ?? '').toString().replaceAll('_', ' '),
                                              style: const TextStyle(fontWeight: FontWeight.w700),
                                            ),
                                            subtitle: Text('Signed by: ${c['signedByName']}'),
                                            trailing: ErpStatusChip(status: 'SIGNED'),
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

  Future<void> _showAddAllergyDialog(BuildContext ctx, String patientId) async {
    final substanceCtrl = TextEditingController();
    final reactionCtrl = TextEditingController();
    String type = 'DRUG';
    String severity = 'SEVERE';

    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: const Text('Record Patient Allergy'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                value: type,
                decoration: const InputDecoration(labelText: 'Type', isDense: true),
                items: const ['DRUG', 'FOOD', 'ENVIRONMENTAL']
                    .map((t) => DropdownMenuItem(value: t, child: Text(t)))
                    .toList(),
                onChanged: (v) => setD(() => type = v ?? 'DRUG'),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: substanceCtrl,
                decoration: const InputDecoration(labelText: 'Substance (e.g. Penicillin)', isDense: true),
              ),
              const SizedBox(height: 8),
              DropdownButtonFormField<String>(
                value: severity,
                decoration: const InputDecoration(labelText: 'Severity', isDense: true),
                items: const ['SEVERE', 'MODERATE', 'MILD']
                    .map((s) => DropdownMenuItem(value: s, child: Text(s)))
                    .toList(),
                onChanged: (v) => setD(() => severity = v ?? 'SEVERE'),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: reactionCtrl,
                decoration: const InputDecoration(labelText: 'Reaction', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (substanceCtrl.text.trim().isEmpty) return;
                await ref.read(erpApiServiceProvider).addPatientAllergy(patientId, {
                  'allergenType': type,
                  'substanceName': substanceCtrl.text.trim(),
                  'severity': severity,
                  if (reactionCtrl.text.trim().isNotEmpty) 'reaction': reactionCtrl.text.trim(),
                });
                if (dCtx.mounted) Navigator.pop(dCtx);
              },
              child: const Text('Save'),
            ),
          ],
        ),
      ),
    );
    substanceCtrl.dispose();
    reactionCtrl.dispose();
  }

  Future<void> _showRecordConsentDialog(BuildContext ctx, String patientId, String defaultSigner) async {
    final signerCtrl = TextEditingController(text: defaultSigner);
    String consentType = 'GENERAL_TREATMENT';

    await showDialog<void>(
      context: ctx,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: const Text('Record Signed Consent'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                value: consentType,
                decoration: const InputDecoration(labelText: 'Consent Type', isDense: true),
                items: const ['GENERAL_TREATMENT', 'SURGERY', 'DATA_SHARING', 'TELEHEALTH']
                    .map((c) => DropdownMenuItem(value: c, child: Text(c.replaceAll('_', ' '))))
                    .toList(),
                onChanged: (v) => setD(() => consentType = v ?? 'GENERAL_TREATMENT'),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: signerCtrl,
                decoration: const InputDecoration(labelText: 'Signed By Name', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (signerCtrl.text.trim().isEmpty) return;
                await ref.read(erpApiServiceProvider).recordPatientConsent(patientId, {
                  'branchId': ref.read(erpContextProvider).activeBranchId,
                  'consentType': consentType,
                  'signedByName': signerCtrl.text.trim(),
                });
                if (dCtx.mounted) Navigator.pop(dCtx);
              },
              child: const Text('Record'),
            ),
          ],
        ),
      ),
    );
    signerCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text('Global Patient MPI ($_total)'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh), onPressed: _load),
        ],
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openRegisterModal,
        icon: const Icon(Icons.person_add_alt_1),
        label: const Text('Register MPI'),
      ),
      body: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          children: [
            ErpBranchSwitcherBar(onBranchChanged: _load),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    controller: _searchCtrl,
                    decoration: InputDecoration(
                      hintText: 'Search MRN, name, phone...',
                      prefixIcon: const Icon(Icons.search),
                      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
                      isDense: true,
                    ),
                    onSubmitted: (_) => _load(),
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton.tonal(onPressed: _load, child: const Text('Search')),
              ],
            ),
            const SizedBox(height: 8),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    controller: _mrnCtrl,
                    decoration: InputDecoration(
                      hintText: 'Exact MRN (HSP-2026-000001)',
                      prefixIcon: const Icon(Icons.qr_code_scanner),
                      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
                      isDense: true,
                    ),
                    onSubmitted: (_) => _lookupMrn(),
                  ),
                ),
                const SizedBox(width: 8),
                OutlinedButton(onPressed: _lookupMrn, child: const Text('Lookup')),
              ],
            ),
            const SizedBox(height: 12),
            Expanded(
              child: _loading
                  ? const Center(child: CircularProgressIndicator())
                  : _patients.isEmpty
                      ? const ErpEmptyState(
                          icon: Icons.badge_outlined,
                          message: 'No Global MPI patients registered yet.',
                        )
                      : RefreshIndicator(
                          onRefresh: _load,
                          child: ListView.separated(
                            itemCount: _patients.length,
                            separatorBuilder: (_, __) => const SizedBox(height: 8),
                            itemBuilder: (_, i) {
                              final p = _patients[i];
                              return Card(
                                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                                child: ListTile(
                                  onTap: () => _openPatientDetailSheet(p),
                                  leading: CircleAvatar(
                                    backgroundColor: AppColors.primary.withValues(alpha: 0.14),
                                    child: Text(
                                      ((p['firstName'] ?? 'P').toString().isNotEmpty)
                                          ? p['firstName'].toString()[0].toUpperCase()
                                          : 'P',
                                      style: const TextStyle(
                                        color: AppColors.primary,
                                        fontWeight: FontWeight.w900,
                                      ),
                                    ),
                                  ),
                                  title: Text(
                                    '${p['firstName']} ${p['lastName']}',
                                    style: const TextStyle(fontWeight: FontWeight.w800),
                                  ),
                                  subtitle: Text(
                                    '${p['mrn']} · ${p['gender']} · DOB ${p['dateOfBirth']}\n${p['phone'] ?? p['email'] ?? 'AES-256-GCM PII Protected'}',
                                  ),
                                  isThreeLine: true,
                                  trailing: ErpStatusChip(
                                    status: (p['primaryPayerType'] ?? 'SELF').toString(),
                                  ),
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
