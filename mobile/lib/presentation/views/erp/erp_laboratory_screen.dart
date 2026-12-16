import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpLaboratoryScreen extends ConsumerStatefulWidget {
  const ErpLaboratoryScreen({super.key});

  @override
  ConsumerState<ErpLaboratoryScreen> createState() => _ErpLaboratoryScreenState();
}

class _ErpLaboratoryScreenState extends ConsumerState<ErpLaboratoryScreen>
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
        api.getLabOrders(pageSize: 40),
        api.getLabCatalog(),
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
      showErpSnack(context, 'Lab load error: $e', isError: true);
    }
  }

  Future<void> _openCreateOrderModal() async {
    if (_catalog.isEmpty) {
      showErpSnack(context, 'Lab test catalog is empty.', isError: true);
      return;
    }
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    String priority = 'ROUTINE';
    final indicationCtrl = TextEditingController();
    final selectedIds = <String>{};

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
          child: SizedBox(
            height: MediaQuery.of(ctx).size.height * 0.76,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  'New Lab Order — ${patient.fullName}',
                  style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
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
                const SizedBox(height: 8),
                TextField(
                  controller: indicationCtrl,
                  decoration: const InputDecoration(labelText: 'Clinical Indication', isDense: true),
                ),
                const SizedBox(height: 10),
                Text(
                  'Select LOINC Tests (${selectedIds.length} selected)',
                  style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                ),
                const SizedBox(height: 6),
                Expanded(
                  child: ListView.builder(
                    itemCount: _catalog.length,
                    itemBuilder: (_, i) {
                      final t = _catalog[i];
                      final id = t['id'].toString();
                      final checked = selectedIds.contains(id);
                      return CheckboxListTile(
                        dense: true,
                        value: checked,
                        title: Text('${t['testCode']} — ${t['name']}'),
                        subtitle: Text('${t['department']} · ${t['sampleType']} · \$${t['defaultPrice']}'),
                        onChanged: (v) {
                          setM(() {
                            if (v == true) {
                              selectedIds.add(id);
                            } else {
                              selectedIds.remove(id);
                            }
                          });
                        },
                      );
                    },
                  ),
                ),
                const SizedBox(height: 10),
                FilledButton(
                  onPressed: () async {
                    if (selectedIds.isEmpty) {
                      showErpSnack(ctx, 'Select at least one test.', isError: true);
                      return;
                    }
                    try {
                      final res = await ref.read(erpApiServiceProvider).createLabOrder({
                        'patientId': patient.id,
                        'priority': priority,
                        'clinicalIndication': indicationCtrl.text.trim().isEmpty ? null : indicationCtrl.text.trim(),
                        'testCatalogItemIds': selectedIds.toList(),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(context, 'Lab Order created: ${res['orderNumber'] ?? 'OK'}');
                        _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, 'Order failed: $e', isError: true);
                    }
                  },
                  child: const Text('Submit Lab Order'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    indicationCtrl.dispose();
  }

  Future<void> _collectSampleDialog(String orderId) async {
    String sampleType = 'BLOOD';
    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: const Text('Collect Lab Sample'),
          content: DropdownButtonFormField<String>(
            value: sampleType,
            decoration: const InputDecoration(labelText: 'Specimen Type', isDense: true),
            items: const [
              DropdownMenuItem(value: 'BLOOD', child: Text('BLOOD')),
              DropdownMenuItem(value: 'URINE', child: Text('URINE')),
              DropdownMenuItem(value: 'SWAB', child: Text('SWAB')),
              DropdownMenuItem(value: 'SERUM', child: Text('SERUM')),
              DropdownMenuItem(value: 'STOOL', child: Text('STOOL')),
              DropdownMenuItem(value: 'CSF', child: Text('CSF')),
            ],
            onChanged: (v) => setD(() => sampleType = v ?? 'BLOOD'),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                try {
                  final res = await ref.read(erpApiServiceProvider).collectLabSample(orderId, sampleType);
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Collected barcode: ${res['barcode'] ?? 'OK'}');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Collect failed: $e', isError: true);
                }
              },
              child: const Text('Generate Barcode'),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _enterOrAmendResultDialog(Map<String, dynamic> item, {required bool isAmend}) async {
    final current = item['currentResult'] as Map<String, dynamic>?;
    final numCtrl = TextEditingController(text: current?['numericValue']?.toString() ?? '');
    final textCtrl = TextEditingController(text: current?['textValue']?.toString() ?? '');
    final reasonCtrl = TextEditingController();
    String? manualFlag;

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('${isAmend ? 'Amend' : 'Enter'} Result — ${item['testCode']}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextField(
                  controller: numCtrl,
                  keyboardType: const TextInputType.numberWithOptions(decimal: true),
                  decoration: InputDecoration(
                    labelText: 'Numeric Value (${item['unit'] ?? ''})',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: textCtrl,
                  decoration: const InputDecoration(labelText: 'Text / Qualitative Value', isDense: true),
                ),
                const SizedBox(height: 8),
                DropdownButtonFormField<String?>(
                  value: manualFlag,
                  decoration: const InputDecoration(labelText: 'Flag Override (optional)', isDense: true),
                  items: const [
                    DropdownMenuItem(value: null, child: Text('Auto-calculate from reference range')),
                    DropdownMenuItem(value: 'NORMAL', child: Text('NORMAL')),
                    DropdownMenuItem(value: 'HIGH', child: Text('HIGH')),
                    DropdownMenuItem(value: 'LOW', child: Text('LOW')),
                    DropdownMenuItem(value: 'CRITICAL_HIGH', child: Text('CRITICAL_HIGH')),
                    DropdownMenuItem(value: 'CRITICAL_LOW', child: Text('CRITICAL_LOW')),
                  ],
                  onChanged: (v) => setD(() => manualFlag = v),
                ),
                if (isAmend) ...[
                  const SizedBox(height: 8),
                  TextField(
                    controller: reasonCtrl,
                    decoration: const InputDecoration(labelText: 'Amendment Reason *', isDense: true),
                  ),
                ],
              ],
            ),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                final numVal = double.tryParse(numCtrl.text.trim());
                final txtVal = textCtrl.text.trim().isEmpty ? null : textCtrl.text.trim();
                if (numVal == null && txtVal == null) {
                  showErpSnack(dCtx, 'Enter a numeric or text value.', isError: true);
                  return;
                }
                if (isAmend && reasonCtrl.text.trim().length < 3) {
                  showErpSnack(dCtx, 'Amendment reason (3+ chars) required.', isError: true);
                  return;
                }
                try {
                  final api = ref.read(erpApiServiceProvider);
                  if (isAmend) {
                    await api.amendLabResult(item['id'].toString(), {
                      'numericValue': numVal,
                      'textValue': txtVal,
                      'manualFlag': manualFlag,
                      'amendmentReason': reasonCtrl.text.trim(),
                    });
                  } else {
                    await api.enterLabResult(item['id'].toString(), {
                      'numericValue': numVal,
                      'textValue': txtVal,
                      'manualFlag': manualFlag,
                    });
                  }
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, isAmend ? 'Result amended.' : 'Result saved.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Save failed: $e', isError: true);
                }
              },
              child: Text(isAmend ? 'Submit Amendment' : 'Save Result'),
            ),
          ],
        ),
      ),
    );
    numCtrl.dispose();
    textCtrl.dispose();
    reasonCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Laboratory LIS'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
        bottom: TabBar(
          controller: _tabController,
          tabs: const [
            Tab(icon: Icon(Icons.biotech_outlined), text: 'Lab Orders'),
            Tab(icon: Icon(Icons.menu_book_outlined), text: 'LOINC Catalog'),
          ],
        ),
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openCreateOrderModal,
        icon: const Icon(Icons.add_rounded),
        label: const Text('Lab Order'),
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
        icon: Icons.biotech_outlined,
        message: 'No lab orders found. Tap "Lab Order" to order tests.',
      );
    }
    return RefreshIndicator(
      onRefresh: _loadAll,
      child: ListView.builder(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 84),
        itemCount: _orders.length,
        itemBuilder: (itemCtx, idx) {
          final order = _orders[idx];
          final items = (order['items'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];
          final samples = (order['samples'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];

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
                          '${order['orderNumber'] ?? 'LAB'}',
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
                        ),
                      ),
                      ErpStatusChip(status: (order['priority'] ?? 'ROUTINE').toString()),
                      const SizedBox(width: 6),
                      ErpStatusChip(status: (order['status'] ?? 'ORDERED').toString()),
                    ],
                  ),
                  if ((order['clinicalIndication'] ?? '').toString().isNotEmpty) ...[
                    const SizedBox(height: 4),
                    Text(
                      'Indication: ${order['clinicalIndication']}',
                      style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                    ),
                  ],
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      Text('Samples (${samples.length})', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12)),
                      const Spacer(),
                      TextButton.icon(
                        onPressed: () => _collectSampleDialog(order['id'].toString()),
                        icon: const Icon(Icons.qr_code_scanner_rounded, size: 16),
                        label: const Text('Collect Sample'),
                      ),
                    ],
                  ),
                  ...samples.map((s) {
                    final st = (s['status'] ?? '').toString().toUpperCase();
                    return Padding(
                      padding: const EdgeInsets.only(bottom: 6),
                      child: Row(
                        children: [
                          Expanded(
                            child: Text(
                              '${s['barcode']} (${s['sampleType']})',
                              style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600),
                            ),
                          ),
                          ErpStatusChip(status: st),
                          if (st == 'COLLECTED') ...[
                            const SizedBox(width: 6),
                            IconButton(
                              tooltip: 'Accept sample in lab',
                              icon: const Icon(Icons.check_circle, color: AppColors.success, size: 20),
                              onPressed: () async {
                                try {
                                  await ref.read(erpApiServiceProvider).receiveLabSample(s['id'].toString(), true);
                                  if (itemCtx.mounted) {
                                    showErpSnack(itemCtx, 'Sample ${s['barcode']} received.');
                                    _loadAll();
                                  }
                                } catch (e) {
                                  if (itemCtx.mounted) showErpSnack(itemCtx, 'Receive failed: $e', isError: true);
                                }
                              },
                            ),
                          ],
                        ],
                      ),
                    );
                  }),
                  const Divider(height: 16),
                  Text('Test Items (${items.length})', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12)),
                  const SizedBox(height: 6),
                  ...items.map((item) {
                    final cur = item['currentResult'] as Map<String, dynamic>?;
                    final isVerified = cur?['isVerified'] == true;
                    final displayVal = cur == null
                        ? 'Pending'
                        : '${cur['numericValue'] ?? cur['textValue'] ?? '-'} ${item['unit'] ?? ''}';
                    final flag = cur?['flag']?.toString() ?? 'PENDING';

                    return Container(
                      margin: const EdgeInsets.only(bottom: 8),
                      padding: const EdgeInsets.all(10),
                      decoration: BoxDecoration(
                        borderRadius: BorderRadius.circular(12),
                        color: Theme.of(itemCtx).colorScheme.surfaceContainerHighest.withValues(alpha: 0.35),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Expanded(
                                child: Text(
                                  '${item['testCode']} — ${item['testName']}',
                                  style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                                ),
                              ),
                              ErpStatusChip(status: flag),
                            ],
                          ),
                          const SizedBox(height: 4),
                          Text(
                            'Value: $displayVal · Ref: ${cur?['referenceRangeText'] ?? '-'}',
                            style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                          ),
                          const SizedBox(height: 6),
                          Wrap(
                            spacing: 8,
                            children: [
                              if (!isVerified)
                                OutlinedButton(
                                  onPressed: () => _enterOrAmendResultDialog(item, isAmend: false),
                                  child: Text(cur == null ? 'Enter Result' : 'Edit Result'),
                                ),
                              if (cur != null && !isVerified)
                                FilledButton.tonal(
                                  onPressed: () async {
                                    try {
                                      await ref.read(erpApiServiceProvider).verifyLabResult(item['id'].toString());
                                      if (itemCtx.mounted) {
                                        showErpSnack(itemCtx, '${item['testCode']} verified.');
                                        _loadAll();
                                      }
                                    } catch (e) {
                                      if (itemCtx.mounted) showErpSnack(itemCtx, 'Verify failed: $e', isError: true);
                                    }
                                  },
                                  child: const Text('Verify'),
                                ),
                              if (isVerified)
                                OutlinedButton(
                                  onPressed: () => _enterOrAmendResultDialog(item, isAmend: true),
                                  child: const Text('Amend Verified'),
                                ),
                            ],
                          ),
                        ],
                      ),
                    );
                  }),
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
    final filtered = _catalog.where((c) {
      if (_catalogQuery.trim().isEmpty) return true;
      final q = _catalogQuery.toLowerCase();
      return '${c['testCode']} ${c['name']} ${c['department']} ${c['loincCode'] ?? ''}'
          .toLowerCase()
          .contains(q);
    }).toList();

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
          child: TextField(
            decoration: InputDecoration(
              hintText: 'Filter by code, LOINC, or test name...',
              prefixIcon: const Icon(Icons.search),
              isDense: true,
              border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
            ),
            onChanged: (v) => setState(() => _catalogQuery = v),
          ),
        ),
        Expanded(
          child: filtered.isEmpty
              ? const ErpEmptyState(icon: Icons.biotech_outlined, message: 'No matching lab catalog tests.')
              : ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 4, 16, 84),
                  itemCount: filtered.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, idx) {
                    final t = filtered[idx];
                    return ListTile(
                      title: Text('${t['testCode']} — ${t['name']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                      subtitle: Text(
                        '${t['department']} · ${t['sampleType']} · LOINC: ${t['loincCode'] ?? '-'} · TAT ${t['turnaroundHours']}h',
                      ),
                      trailing: Text(
                        '\$${t['defaultPrice']}',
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
