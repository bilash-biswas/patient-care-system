import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/core/network/dio_client.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpPharmacyScreen extends ConsumerStatefulWidget {
  const ErpPharmacyScreen({super.key});

  @override
  ConsumerState<ErpPharmacyScreen> createState() => _ErpPharmacyScreenState();
}

class _ErpPharmacyScreenState extends ConsumerState<ErpPharmacyScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabController;
  List<Map<String, dynamic>> _formulary = const [];
  List<Map<String, dynamic>> _batches = const [];
  List<Map<String, dynamic>> _refills = const [];
  Map<String, dynamic> _alerts = const {};
  bool _loading = true;

  // Dispense form state
  PickedMpiPatient? _dispensePatient;
  String? _selectedDrugId;
  final _qtyCtrl = TextEditingController(text: '10');
  bool _overrideAllergy = false;
  bool _dispensing = false;
  Map<String, dynamic>? _lastDispense;

  @override
  void initState() {
    super.initState();
    _tabController = TabController(length: 3, vsync: this);
    Future.microtask(_loadAll);
  }

  @override
  void dispose() {
    _tabController.dispose();
    _qtyCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadAll() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final formularyFuture = api.getPharmacyFormulary();
      final batchesFuture = api.getDrugBatches();
      final alertsFuture = api.getPharmacyAlerts();
      final refillsFuture = api.getPharmacyRefills().catchError((_) => <Map<String, dynamic>>[]);

      final formulary = await formularyFuture;
      final batches = await batchesFuture;
      final alerts = await alertsFuture;
      final refills = await refillsFuture;

      if (!mounted) return;
      setState(() {
        _formulary = formulary;
        _batches = batches;
        _alerts = alerts;
        _refills = refills;
        if (_selectedDrugId == null && formulary.isNotEmpty) {
          _selectedDrugId = formulary.first['id'].toString();
        }
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'Pharmacy load error: $e', isError: true);
    }
  }

  Future<void> _executeDispense() async {
    if (_dispensePatient == null || _selectedDrugId == null) {
      showErpSnack(context, 'Select a Global MPI patient and formulary drug.', isError: true);
      return;
    }
    final qty = double.tryParse(_qtyCtrl.text.trim()) ?? 0;
    if (qty <= 0) {
      showErpSnack(context, 'Quantity must be greater than zero.', isError: true);
      return;
    }
    setState(() => _dispensing = true);
    try {
      final key = DioClient.newIdempotencyKey('DSP');
      final res = await ref.read(erpApiServiceProvider).dispenseMedications(
        {
          'patientId': _dispensePatient!.id,
          'storeLocationCode': 'MAIN_PHARMACY',
          'overrideAllergyWarning': _overrideAllergy,
          'lines': [
            {
              'formularyItemId': _selectedDrugId,
              'quantity': qty,
            },
          ],
        },
        key,
      );
      if (!mounted) return;
      setState(() {
        _lastDispense = res;
        _dispensing = false;
      });
      showErpSnack(context, 'Dispensed ${res['dispenseNumber'] ?? 'OK'} · Total \$${res['totalAmount'] ?? 0}');
      _loadAll();
    } catch (e) {
      if (!mounted) return;
      setState(() => _dispensing = false);
      showErpSnack(context, 'Dispense blocked/failed: $e', isError: true);
    }
  }

  Future<void> _openReceiveBatchModal() async {
    if (_formulary.isEmpty) {
      showErpSnack(context, 'Formulary is empty.', isError: true);
      return;
    }
    String drugId = _formulary.first['id'].toString();
    final batchCtrl = TextEditingController(text: 'LOT-${DateTime.now().millisecondsSinceEpoch % 100000}');
    final nextYear = DateTime.now().add(const Duration(days: 365));
    final expiryCtrl = TextEditingController(
      text: '${nextYear.year}-${nextYear.month.toString().padLeft(2, '0')}-${nextYear.day.toString().padLeft(2, '0')}',
    );
    final qtyCtrl = TextEditingController(text: '100');
    final costCtrl = TextEditingController(text: '1.50');
    final sellCtrl = TextEditingController(text: '3.00');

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
                const Text('Receive Drug Batch (FEFO)', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800)),
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  value: drugId,
                  isExpanded: true,
                  decoration: const InputDecoration(labelText: 'Formulary Drug *', isDense: true),
                  items: _formulary
                      .map((f) => DropdownMenuItem(
                            value: f['id'].toString(),
                            child: Text('${f['drugCode']} — ${f['genericName']} ${f['strength']}'),
                          ))
                      .toList(),
                  onChanged: (v) => setM(() => drugId = v ?? drugId),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: batchCtrl,
                  decoration: const InputDecoration(labelText: 'Batch / Lot Number *', isDense: true),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: expiryCtrl,
                  decoration: const InputDecoration(labelText: 'Expiry Date (YYYY-MM-DD) *', isDense: true),
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: qtyCtrl,
                        keyboardType: const TextInputType.numberWithOptions(decimal: true),
                        decoration: const InputDecoration(labelText: 'Quantity', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: costCtrl,
                        keyboardType: const TextInputType.numberWithOptions(decimal: true),
                        decoration: const InputDecoration(labelText: 'Unit Cost', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: sellCtrl,
                        keyboardType: const TextInputType.numberWithOptions(decimal: true),
                        decoration: const InputDecoration(labelText: 'Sell Price', isDense: true),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    try {
                      await ref.read(erpApiServiceProvider).receiveDrugBatch({
                        'formularyItemId': drugId,
                        'storeLocationCode': 'MAIN_PHARMACY',
                        'batchNumber': batchCtrl.text.trim(),
                        'expiryDate': expiryCtrl.text.trim(),
                        'quantity': double.tryParse(qtyCtrl.text.trim()) ?? 1,
                        'unitCost': double.tryParse(costCtrl.text.trim()) ?? 0,
                        'sellingPrice': double.tryParse(sellCtrl.text.trim()),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(context, 'Batch ${batchCtrl.text.trim()} received into MAIN_PHARMACY.');
                        _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, 'Batch receive failed: $e', isError: true);
                    }
                  },
                  child: const Text('Receive Batch'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
    batchCtrl.dispose();
    expiryCtrl.dispose();
    qtyCtrl.dispose();
    costCtrl.dispose();
    sellCtrl.dispose();
  }

  Future<void> _openCreateRefillModal() async {
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;
    final prescriptions = await ref
        .read(erpApiServiceProvider)
        .getClinicalPrescriptions(patientId: patient.id)
        .catchError((_) => <Map<String, dynamic>>[]);
    if (!mounted) return;

    String? rxId = prescriptions.isNotEmpty ? prescriptions.first['id'].toString() : null;
    final rxManualCtrl = TextEditingController(text: rxId ?? '');
    final notesCtrl = TextEditingController();

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Refill Request — ${patient.fullName}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (prescriptions.isNotEmpty)
                DropdownButtonFormField<String>(
                  value: rxId,
                  isExpanded: true,
                  decoration: const InputDecoration(labelText: 'Select e-Rx', isDense: true),
                  items: prescriptions
                      .map((r) => DropdownMenuItem(
                            value: r['id'].toString(),
                            child: Text('${r['prescriptionNumber'] ?? r['id']}'),
                          ))
                      .toList(),
                  onChanged: (v) {
                    setD(() {
                      rxId = v;
                      rxManualCtrl.text = v ?? '';
                    });
                  },
                )
              else
                TextField(
                  controller: rxManualCtrl,
                  decoration: const InputDecoration(labelText: 'Prescription UUID *', isDense: true),
                ),
              const SizedBox(height: 8),
              TextField(
                controller: notesCtrl,
                decoration: const InputDecoration(labelText: 'Patient / Pharmacist Notes', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                final targetRx = rxManualCtrl.text.trim();
                if (targetRx.isEmpty) {
                  showErpSnack(dCtx, 'Prescription ID is required.', isError: true);
                  return;
                }
                try {
                  await ref.read(erpApiServiceProvider).createPharmacyRefill({
                    'patientId': patient.id,
                    'prescriptionId': targetRx,
                    'notes': notesCtrl.text.trim().isEmpty ? null : notesCtrl.text.trim(),
                  });
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Refill request submitted.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Refill failed: $e', isError: true);
                }
              },
              child: const Text('Submit Refill'),
            ),
          ],
        ),
      ),
    );
    rxManualCtrl.dispose();
    notesCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final low = (_alerts['lowStockCount'] as num?)?.toInt() ?? 0;
    final near = (_alerts['nearExpiryCount'] as num?)?.toInt() ?? 0;
    final expired = (_alerts['expiredCount'] as num?)?.toInt() ?? 0;
    final totalAlerts = low + near + expired;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Pharmacy FEFO'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
        bottom: TabBar(
          controller: _tabController,
          tabs: const [
            Tab(icon: Icon(Icons.medication_outlined), text: 'Dispense'),
            Tab(icon: Icon(Icons.inventory_2_outlined), text: 'Batches'),
            Tab(icon: Icon(Icons.autorenew_rounded), text: 'Refills'),
          ],
        ),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 6),
            child: ErpBranchSwitcherBar(onBranchChanged: _loadAll),
          ),
          if (totalAlerts > 0)
            Container(
              margin: const EdgeInsets.fromLTRB(16, 4, 16, 6),
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
              decoration: BoxDecoration(
                color: (expired > 0 ? AppColors.error : AppColors.warning).withValues(alpha: 0.14),
                borderRadius: BorderRadius.circular(14),
                border: Border.all(
                  color: (expired > 0 ? AppColors.error : AppColors.warning).withValues(alpha: 0.4),
                ),
              ),
              child: Row(
                children: [
                  Icon(
                    Icons.warning_amber_rounded,
                    color: expired > 0 ? AppColors.error : AppColors.warning,
                    size: 20,
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      'FEFO Alerts · Low Stock: $low · Near Expiry: $near · Expired: $expired',
                      style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
                    ),
                  ),
                ],
              ),
            ),
          Expanded(
            child: TabBarView(
              controller: _tabController,
              children: [
                _buildDispenseTab(),
                _buildBatchesTab(),
                _buildRefillsTab(),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildDispenseTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        Card(
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const Text('FEFO Idempotent Dispense', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800)),
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  onPressed: () async {
                    final p = await showErpPatientPicker(context, ref);
                    if (p != null) setState(() => _dispensePatient = p);
                  },
                  icon: const Icon(Icons.person_search_rounded),
                  label: Text(
                    _dispensePatient != null
                        ? '${_dispensePatient!.fullName} (${_dispensePatient!.mrn})'
                        : 'Select Global MPI Patient *',
                  ),
                ),
                const SizedBox(height: 10),
                if (_formulary.isNotEmpty)
                  DropdownButtonFormField<String>(
                    value: _selectedDrugId,
                    isExpanded: true,
                    decoration: const InputDecoration(labelText: 'Formulary Medication *', isDense: true),
                    items: _formulary
                        .map((f) => DropdownMenuItem(
                              value: f['id'].toString(),
                              child: Text(
                                '${f['drugCode']} — ${f['genericName']} ${f['strength']} (\$${f['defaultUnitPrice']})',
                                overflow: TextOverflow.ellipsis,
                              ),
                            ))
                        .toList(),
                    onChanged: (v) => setState(() => _selectedDrugId = v),
                  ),
                const SizedBox(height: 10),
                TextField(
                  controller: _qtyCtrl,
                  keyboardType: const TextInputType.numberWithOptions(decimal: true),
                  decoration: const InputDecoration(labelText: 'Quantity to Dispense *', isDense: true),
                ),
                const SizedBox(height: 6),
                SwitchListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Override Severe Allergy Block', style: TextStyle(fontSize: 13)),
                  subtitle: const Text('Pharmacist clinical override when patient has severe allergy'),
                  value: _overrideAllergy,
                  onChanged: (v) => setState(() => _overrideAllergy = v),
                ),
                const SizedBox(height: 10),
                FilledButton.icon(
                  onPressed: _dispensing ? null : _executeDispense,
                  icon: const Icon(Icons.local_pharmacy_rounded),
                  label: Text(_dispensing ? 'Dispensing...' : 'Dispense (FEFO)'),
                ),
              ],
            ),
          ),
        ),
        if (_lastDispense != null) ...[
          const SizedBox(height: 14),
          Card(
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
                          'Receipt ${_lastDispense!['dispenseNumber']}',
                          style: const TextStyle(fontWeight: FontWeight.w800),
                        ),
                      ),
                      ErpStatusChip(status: (_lastDispense!['status'] ?? 'DISPENSED').toString()),
                    ],
                  ),
                  const SizedBox(height: 6),
                  Text('Total Billed: \$${_lastDispense!['totalAmount'] ?? 0}'),
                  ...((_lastDispense!['items'] as List?)?.whereType<Map<String, dynamic>>() ?? const []).map(
                    (it) => Text(
                      '• ${it['genericName']} × ${it['quantityDispensed']} (Lot ${it['batchNumber']}, Exp ${it['batchExpiryDate']})',
                      style: const TextStyle(fontSize: 12),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ],
    );
  }

  Widget _buildBatchesTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
          child: SizedBox(
            width: double.infinity,
            child: FilledButton.tonalIcon(
              onPressed: _openReceiveBatchModal,
              icon: const Icon(Icons.add_box_outlined),
              label: const Text('Receive Drug Batch'),
            ),
          ),
        ),
        Expanded(
          child: _batches.isEmpty
              ? const ErpEmptyState(icon: Icons.inventory_2_outlined, message: 'No pharmacy batches on hand.')
              : RefreshIndicator(
                  onRefresh: _loadAll,
                  child: ListView.separated(
                    padding: const EdgeInsets.all(16),
                    itemCount: _batches.length,
                    separatorBuilder: (_, __) => const SizedBox(height: 8),
                    itemBuilder: (_, idx) {
                      final b = _batches[idx];
                      return Card(
                        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
                        child: ListTile(
                          title: Text(
                            '${b['drugCode']} — ${b['genericName']}',
                            style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13),
                          ),
                          subtitle: Text(
                            'Lot: ${b['batchNumber']} · Exp: ${b['expiryDate']} · Store: ${b['storeLocationCode']}',
                            style: const TextStyle(fontSize: 12),
                          ),
                          trailing: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            crossAxisAlignment: CrossAxisAlignment.end,
                            children: [
                              Text(
                                'Qty ${b['quantityOnHand']}',
                                style: const TextStyle(fontWeight: FontWeight.w800, color: AppColors.primary),
                              ),
                              Text('\$${b['sellingPrice']}', style: const TextStyle(fontSize: 11)),
                            ],
                          ),
                        ),
                      );
                    },
                  ),
                ),
        ),
      ],
    );
  }

  Widget _buildRefillsTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
          child: SizedBox(
            width: double.infinity,
            child: FilledButton.tonalIcon(
              onPressed: _openCreateRefillModal,
              icon: const Icon(Icons.add_circle_outline),
              label: const Text('New Refill Request'),
            ),
          ),
        ),
        Expanded(
          child: _refills.isEmpty
              ? const ErpEmptyState(icon: Icons.autorenew_rounded, message: 'No prescription refill requests.')
              : RefreshIndicator(
                  onRefresh: _loadAll,
                  child: ListView.builder(
                    padding: const EdgeInsets.all(16),
                    itemCount: _refills.length,
                    itemBuilder: (_, idx) {
                      final r = _refills[idx];
                      final isPending = (r['status'] ?? '').toString().toUpperCase() == 'PENDING';
                      return Card(
                        margin: const EdgeInsets.only(bottom: 10),
                        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
                        child: Padding(
                          padding: const EdgeInsets.all(12),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      'Rx ${(r['prescriptionId'] ?? '').toString().substring(0, 8)}',
                                      style: const TextStyle(fontWeight: FontWeight.w800),
                                    ),
                                  ),
                                  ErpStatusChip(status: (r['status'] ?? 'PENDING').toString()),
                                ],
                              ),
                              if ((r['notes'] ?? '').toString().isNotEmpty) ...[
                                const SizedBox(height: 4),
                                Text('Notes: ${r['notes']}', style: const TextStyle(fontSize: 12)),
                              ],
                              if (isPending) ...[
                                const SizedBox(height: 8),
                                Row(
                                  children: [
                                    FilledButton.tonal(
                                      onPressed: () async {
                                        try {
                                          await ref
                                              .read(erpApiServiceProvider)
                                              .decidePharmacyRefill(r['id'].toString(), true, 'Approved via mobile');
                                          if (mounted) {
                                            showErpSnack(context, 'Refill approved.');
                                            _loadAll();
                                          }
                                        } catch (e) {
                                          if (mounted) showErpSnack(context, 'Decision failed: $e', isError: true);
                                        }
                                      },
                                      child: const Text('Approve'),
                                    ),
                                    const SizedBox(width: 8),
                                    OutlinedButton(
                                      onPressed: () async {
                                        try {
                                          await ref
                                              .read(erpApiServiceProvider)
                                              .decidePharmacyRefill(r['id'].toString(), false, 'Denied via mobile');
                                          if (mounted) {
                                            showErpSnack(context, 'Refill denied.');
                                            _loadAll();
                                          }
                                        } catch (e) {
                                          if (mounted) showErpSnack(context, 'Decision failed: $e', isError: true);
                                        }
                                      },
                                      child: const Text('Deny'),
                                    ),
                                  ],
                                ),
                              ],
                            ],
                          ),
                        ),
                      );
                    },
                  ),
                ),
        ),
      ],
    );
  }
}
