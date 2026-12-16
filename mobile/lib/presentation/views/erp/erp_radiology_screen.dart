import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpRadiologyScreen extends ConsumerStatefulWidget {
  const ErpRadiologyScreen({super.key});

  @override
  ConsumerState<ErpRadiologyScreen> createState() => _ErpRadiologyScreenState();
}

class _ErpRadiologyScreenState extends ConsumerState<ErpRadiologyScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabController;
  List<Map<String, dynamic>> _orders = const [];
  List<Map<String, dynamic>> _catalog = const [];
  String _catalogQuery = '';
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
      final results = await Future.wait([
        api.getRadiologyOrders(pageSize: 40),
        api.getRadiologyCatalog(),
      ]);
      if (!mounted) return;
      setState(() {
        _orders = results[0];
        _catalog = results[1];
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'Radiology load error: $e', isError: true);
    }
  }

  Future<void> _openCreateOrderModal() async {
    if (_catalog.isEmpty) {
      showErpSnack(context, 'Radiology procedure catalog is empty.', isError: true);
      return;
    }
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    String procedureId = _catalog.first['id'].toString();
    String priority = 'ROUTINE';
    final indicationCtrl = TextEditingController();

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
                  'New Imaging Order — ${patient.fullName}',
                  style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                ),
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  value: procedureId,
                  isExpanded: true,
                  decoration: const InputDecoration(labelText: 'Imaging Procedure *', isDense: true),
                  items: _catalog
                      .map((p) => DropdownMenuItem(
                            value: p['id'].toString(),
                            child: Text(
                              '[${p['modality']}] ${p['procedureCode']} — ${p['name']}',
                              overflow: TextOverflow.ellipsis,
                            ),
                          ))
                      .toList(),
                  onChanged: (v) => setM(() => procedureId = v ?? procedureId),
                ),
                const SizedBox(height: 10),
                DropdownButtonFormField<String>(
                  value: priority,
                  decoration: const InputDecoration(labelText: 'Priority', isDense: true),
                  items: const [
                    DropdownMenuItem(value: 'ROUTINE', child: Text('ROUTINE')),
                    DropdownMenuItem(value: 'URGENT', child: Text('URGENT')),
                    DropdownMenuItem(value: 'STAT', child: Text('STAT')),
                  ],
                  onChanged: (v) => setM(() => priority = v ?? 'ROUTINE'),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: indicationCtrl,
                  maxLines: 2,
                  decoration: const InputDecoration(labelText: 'Clinical Indication', isDense: true),
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    try {
                      final res = await ref.read(erpApiServiceProvider).createRadiologyOrder({
                        'patientId': patient.id,
                        'procedureId': procedureId,
                        'priority': priority,
                        'clinicalIndication': indicationCtrl.text.trim().isEmpty ? null : indicationCtrl.text.trim(),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(
                          context,
                          'Order ${res['orderNumber'] ?? 'OK'} (Acc: ${res['accessionNumber'] ?? '-'})',
                        );
                        _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, 'Order failed: $e', isError: true);
                    }
                  },
                  child: const Text('Submit Imaging Order'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    indicationCtrl.dispose();
  }

  Future<void> _attachStudyDialog(Map<String, dynamic> order) async {
    final nowTs = DateTime.now().millisecondsSinceEpoch;
    final uidCtrl = TextEditingController(text: '1.2.826.0.1.3680043.8.498.$nowTs');
    final orthancCtrl = TextEditingController();
    final seriesCtrl = TextEditingController(text: '2');
    final instancesCtrl = TextEditingController(text: '48');

    await showDialog<void>(
      context: context,
      builder: (dCtx) => AlertDialog(
        title: Text('Attach DICOM Study — ${order['orderNumber']}'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: uidCtrl,
                decoration: const InputDecoration(labelText: 'StudyInstanceUID *', isDense: true),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: orthancCtrl,
                decoration: const InputDecoration(labelText: 'Orthanc Study ID (optional)', isDense: true),
              ),
              const SizedBox(height: 8),
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: seriesCtrl,
                      keyboardType: TextInputType.number,
                      decoration: const InputDecoration(labelText: 'Series Count', isDense: true),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: TextField(
                      controller: instancesCtrl,
                      keyboardType: TextInputType.number,
                      decoration: const InputDecoration(labelText: 'Instances', isDense: true),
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
              if (uidCtrl.text.trim().isEmpty) return;
              try {
                await ref.read(erpApiServiceProvider).attachDicomStudy(
                  order['id'].toString(),
                  {
                    'studyInstanceUid': uidCtrl.text.trim(),
                    'orthancStudyId': orthancCtrl.text.trim().isEmpty ? null : orthancCtrl.text.trim(),
                    'modality': order['modality'],
                    'seriesCount': int.tryParse(seriesCtrl.text.trim()) ?? 1,
                    'instanceCount': int.tryParse(instancesCtrl.text.trim()) ?? 1,
                  },
                );
                if (dCtx.mounted) Navigator.pop(dCtx);
                if (mounted) {
                  showErpSnack(context, 'DICOM study attached to ${order['orderNumber']}.');
                  _loadAll();
                }
              } catch (e) {
                if (dCtx.mounted) showErpSnack(dCtx, 'Attach failed: $e', isError: true);
              }
            },
            child: const Text('Attach Study'),
          ),
        ],
      ),
    );
    uidCtrl.dispose();
    orthancCtrl.dispose();
    seriesCtrl.dispose();
    instancesCtrl.dispose();
  }

  Future<void> _reportDialog(Map<String, dynamic> order, {required bool isAddendum}) async {
    final current = order['currentReport'] as Map<String, dynamic>?;
    final findingsCtrl = TextEditingController(text: current?['findings']?.toString() ?? '');
    final impressionCtrl = TextEditingController(text: current?['impression']?.toString() ?? '');
    final reasonCtrl = TextEditingController();
    bool isCritical = current?['isCriticalFinding'] == true;

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('${isAddendum ? 'Add Addendum' : 'Radiology Report'} — ${order['orderNumber']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextField(
                  controller: findingsCtrl,
                  maxLines: 3,
                  decoration: const InputDecoration(labelText: 'Findings *', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: impressionCtrl,
                  maxLines: 2,
                  decoration: const InputDecoration(labelText: 'Impression *', isDense: true),
                ),
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  value: isCritical,
                  title: const Text('Critical Finding (Immediate Alert)', style: TextStyle(fontSize: 13)),
                  onChanged: (v) => setD(() => isCritical = v == true),
                ),
                if (isAddendum)
                  TextField(
                    controller: reasonCtrl,
                    decoration: const InputDecoration(labelText: 'Addendum Reason *', isDense: true),
                  ),
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (findingsCtrl.text.trim().length < 3 || impressionCtrl.text.trim().length < 3) {
                  showErpSnack(dCtx, 'Findings and impression (3+ chars) are required.', isError: true);
                  return;
                }
                if (isAddendum && reasonCtrl.text.trim().length < 3) {
                  showErpSnack(dCtx, 'Addendum reason (3+ chars) is required.', isError: true);
                  return;
                }
                try {
                  final api = ref.read(erpApiServiceProvider);
                  if (isAddendum) {
                    await api.addRadiologyReportAddendum(order['id'].toString(), {
                      'findings': findingsCtrl.text.trim(),
                      'impression': impressionCtrl.text.trim(),
                      'isCriticalFinding': isCritical,
                      'addendumReason': reasonCtrl.text.trim(),
                    });
                  } else {
                    await api.saveRadiologyReportDraft(order['id'].toString(), {
                      'findings': findingsCtrl.text.trim(),
                      'impression': impressionCtrl.text.trim(),
                      'isCriticalFinding': isCritical,
                    });
                  }
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, isAddendum ? 'Addendum signed.' : 'Draft report saved.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Report failed: $e', isError: true);
                }
              },
              child: Text(isAddendum ? 'Sign Addendum' : 'Save Draft'),
            ),
          ],
        ),
      ),
    );
    findingsCtrl.dispose();
    impressionCtrl.dispose();
    reasonCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Radiology RIS / PACS'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
        bottom: TabBar(
          controller: _tabController,
          tabs: const [
            Tab(icon: Icon(Icons.medical_information_outlined), text: 'Imaging Orders'),
            Tab(icon: Icon(Icons.view_list_outlined), text: 'Modality Catalog'),
          ],
        ),
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openCreateOrderModal,
        icon: const Icon(Icons.add_rounded),
        label: const Text('Order Study'),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: ErpBranchSwitcherBar(onBranchChanged: _loadAll),
          ),
          Expanded(
            child: TabBarView(
              controller: _tabController,
              children: [
                _buildOrdersTab(),
                _buildCatalogTab(),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildOrdersTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_orders.isEmpty) {
      return const ErpEmptyState(
        icon: Icons.medical_information_outlined,
        message: 'No radiology orders found. Tap "Order Study" to create one.',
      );
    }
    return RefreshIndicator(
      onRefresh: _loadAll,
      child: ListView.builder(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 84),
        itemCount: _orders.length,
        itemBuilder: (itemCtx, idx) {
          final order = _orders[idx];
          final study = order['study'] as Map<String, dynamic>?;
          final report = order['currentReport'] as Map<String, dynamic>?;
          final reportStatus = (report?['status'] ?? '').toString().toUpperCase();
          final isFinalized = reportStatus == 'FINALIZED';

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
                      ErpStatusChip(status: (order['modality'] ?? 'DX').toString()),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          '${order['orderNumber']} · ${order['procedureName'] ?? ''}',
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                      ErpStatusChip(status: (order['status'] ?? 'ORDERED').toString()),
                    ],
                  ),
                  const SizedBox(height: 4),
                  Text(
                    'Accession: ${order['accessionNumber'] ?? '-'} · Priority: ${order['priority'] ?? 'ROUTINE'}',
                    style: const TextStyle(fontSize: 11, color: AppColors.textSecondary),
                  ),
                  if (study != null) ...[
                    const SizedBox(height: 8),
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.all(8),
                      decoration: BoxDecoration(
                        color: AppColors.info.withValues(alpha: 0.08),
                        borderRadius: BorderRadius.circular(10),
                      ),
                      child: Text(
                        'DICOM UID: ${study['studyInstanceUid']}\n${study['seriesCount']} series · ${study['instanceCount']} images',
                        style: const TextStyle(fontSize: 11, fontWeight: FontWeight.w600),
                      ),
                    ),
                  ],
                  if (report != null) ...[
                    const SizedBox(height: 8),
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.all(10),
                      decoration: BoxDecoration(
                        color: (report['isCriticalFinding'] == true ? AppColors.error : AppColors.success)
                            .withValues(alpha: 0.08),
                        borderRadius: BorderRadius.circular(10),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Text(
                                'Report v${report['version'] ?? 1} ($reportStatus)',
                                style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 12),
                              ),
                              if (report['isCriticalFinding'] == true) ...[
                                const SizedBox(width: 8),
                                const ErpStatusChip(status: 'CRITICAL'),
                              ],
                            ],
                          ),
                          const SizedBox(height: 4),
                          Text('Impression: ${report['impression'] ?? ''}', style: const TextStyle(fontSize: 12)),
                        ],
                      ),
                    ),
                  ],
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      if (study == null)
                        OutlinedButton.icon(
                          onPressed: () => _attachStudyDialog(order),
                          icon: const Icon(Icons.image_outlined, size: 16),
                          label: const Text('Attach DICOM'),
                        ),
                      if (!isFinalized)
                        OutlinedButton.icon(
                          onPressed: () => _reportDialog(order, isAddendum: false),
                          icon: const Icon(Icons.edit_note_rounded, size: 16),
                          label: Text(report == null ? 'Draft Report' : 'Edit Draft'),
                        ),
                      if (report != null && !isFinalized)
                        FilledButton.tonalIcon(
                          onPressed: () async {
                            try {
                              await ref.read(erpApiServiceProvider).finalizeRadiologyReport(order['id'].toString());
                              if (itemCtx.mounted) {
                                showErpSnack(itemCtx, 'Report finalized & signed.');
                                _loadAll();
                              }
                            } catch (e) {
                              if (itemCtx.mounted) showErpSnack(itemCtx, 'Finalize failed: $e', isError: true);
                            }
                          },
                          icon: const Icon(Icons.verified_outlined, size: 16),
                          label: const Text('Finalize'),
                        ),
                      if (isFinalized)
                        OutlinedButton.icon(
                          onPressed: () => _reportDialog(order, isAddendum: true),
                          icon: const Icon(Icons.post_add_rounded, size: 16),
                          label: const Text('Add Addendum'),
                        ),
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

  Widget _buildCatalogTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    final filtered = _catalog.where((p) {
      if (_catalogQuery.trim().isEmpty) return true;
      final q = _catalogQuery.toLowerCase();
      return '${p['procedureCode']} ${p['name']} ${p['modality']} ${p['bodyPart']}'
          .toLowerCase()
          .contains(q);
    }).toList();

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
          child: TextField(
            decoration: InputDecoration(
              hintText: 'Filter by modality, code, or body part...',
              prefixIcon: const Icon(Icons.search),
              isDense: true,
              border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
            ),
            onChanged: (v) => setState(() => _catalogQuery = v),
          ),
        ),
        Expanded(
          child: filtered.isEmpty
              ? const ErpEmptyState(icon: Icons.medical_information_outlined, message: 'No matching procedures.')
              : ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 4, 16, 84),
                  itemCount: filtered.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, idx) {
                    final p = filtered[idx];
                    return ListTile(
                      leading: ErpStatusChip(status: (p['modality'] ?? 'DX').toString()),
                      title: Text('${p['procedureCode']} — ${p['name']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                      subtitle: Text('Body Part: ${p['bodyPart']} · CPT: ${p['cptCode'] ?? '-'} · TAT ${p['turnaroundHours']}h'),
                      trailing: Text(
                        '\$${p['defaultPrice']}',
                        style: const TextStyle(fontWeight: FontWeight.w800, color: AppColors.primary),
                      ),
                    );
                  },
                ),
        ),
      ],
    );
  }
}
