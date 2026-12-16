import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/core/network/dio_client.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpBillingScreen extends ConsumerStatefulWidget {
  const ErpBillingScreen({super.key});

  @override
  ConsumerState<ErpBillingScreen> createState() => _ErpBillingScreenState();
}

class _ErpBillingScreenState extends ConsumerState<ErpBillingScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabController;
  List<Map<String, dynamic>> _invoices = const [];
  List<Map<String, dynamic>> _chargeMaster = const [];
  String _chargeQuery = '';
  bool _loading = true;

  // Cashier shift state
  Map<String, dynamic>? _activeShift;
  Map<String, dynamic>? _lastClosedShift;
  final _floatCtrl = TextEditingController(text: '200.00');
  final _countedCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    _tabController = TabController(length: 3, vsync: this);
    Future.microtask(_loadAll);
  }

  @override
  void dispose() {
    _tabController.dispose();
    _floatCtrl.dispose();
    _countedCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadAll() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final results = await Future.wait([
        api.getErpInvoices(pageSize: 40),
        api.getChargeMaster(),
      ]);
      if (!mounted) return;
      setState(() {
        _invoices = results[0];
        _chargeMaster = results[1];
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'Billing load error: $e', isError: true);
    }
  }

  Future<void> _openCreateInvoiceModal() async {
    if (_chargeMaster.isEmpty) {
      showErpSnack(context, 'Charge master tariff is empty.', isError: true);
      return;
    }
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    String itemCode = _chargeMaster.first['itemCode'].toString();
    final qtyCtrl = TextEditingController(text: '1');
    final descCtrl = TextEditingController();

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
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                'Create ERP Invoice — ${patient.fullName}',
                style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 12),
              DropdownButtonFormField<String>(
                value: itemCode,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Charge Master Tariff *', isDense: true),
                items: _chargeMaster
                    .map((c) => DropdownMenuItem(
                          value: c['itemCode'].toString(),
                          child: Text(
                            '${c['itemCode']} — ${c['name']} (\$${c['unitPrice']})',
                            overflow: TextOverflow.ellipsis,
                          ),
                        ))
                    .toList(),
                onChanged: (v) => setM(() => itemCode = v ?? itemCode),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: qtyCtrl,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                decoration: const InputDecoration(labelText: 'Quantity', isDense: true),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: descCtrl,
                decoration: const InputDecoration(labelText: 'Line Description Override (optional)', isDense: true),
              ),
              const SizedBox(height: 16),
              FilledButton(
                onPressed: () async {
                  try {
                    final res = await ref.read(erpApiServiceProvider).createErpInvoice({
                      'patientId': patient.id,
                      'lines': [
                        {
                          'chargeMasterCode': itemCode,
                          'quantity': double.tryParse(qtyCtrl.text.trim()) ?? 1,
                          'description': descCtrl.text.trim().isEmpty ? null : descCtrl.text.trim(),
                        },
                      ],
                    });
                    if (ctx.mounted) Navigator.pop(ctx);
                    if (mounted) {
                      showErpSnack(context, 'Invoice created: ${res['invoiceNumber'] ?? 'OK'}');
                      _loadAll();
                    }
                  } catch (e) {
                    if (ctx.mounted) showErpSnack(ctx, 'Invoice creation failed: $e', isError: true);
                  }
                },
                child: const Text('Issue Invoice'),
              ),
            ],
          ),
        ),
      ),
    );
    qtyCtrl.dispose();
    descCtrl.dispose();
  }

  Future<void> _collectPaymentDialog(Map<String, dynamic> invoice) async {
    final balance = (invoice['balanceDue'] as num?)?.toDouble() ?? 0;
    final amountCtrl = TextEditingController(text: balance.toStringAsFixed(2));
    final refCtrl = TextEditingController();
    String method = 'CASH';

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Collect Payment — ${invoice['invoiceNumber']}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: amountCtrl,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                decoration: InputDecoration(
                  labelText: 'Amount (Max \$${balance.toStringAsFixed(2)}) *',
                  isDense: true,
                ),
              ),
              const SizedBox(height: 8),
              DropdownButtonFormField<String>(
                value: method,
                decoration: const InputDecoration(labelText: 'Payment Method', isDense: true),
                items: const [
                  DropdownMenuItem(value: 'CASH', child: Text('CASH')),
                  DropdownMenuItem(value: 'CARD', child: Text('CARD')),
                  DropdownMenuItem(value: 'MOBILE_MONEY', child: Text('MOBILE_MONEY')),
                  DropdownMenuItem(value: 'BANK_TRANSFER', child: Text('BANK_TRANSFER')),
                  DropdownMenuItem(value: 'INSURANCE', child: Text('INSURANCE')),
                ],
                onChanged: (v) => setD(() => method = v ?? 'CASH'),
              ),
              const SizedBox(height: 8),
              TextField(
                controller: refCtrl,
                decoration: const InputDecoration(labelText: 'External Ref / Auth Code', isDense: true),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                final amt = double.tryParse(amountCtrl.text.trim()) ?? 0;
                if (amt <= 0) return;
                try {
                  final key = DioClient.newIdempotencyKey('PAY');
                  await ref.read(erpApiServiceProvider).collectInvoicePayment(
                    invoice['id'].toString(),
                    {
                      'amount': amt,
                      'paymentMethod': method,
                      if (_activeShift != null) 'cashierShiftId': _activeShift!['id'],
                      'externalReference': refCtrl.text.trim().isEmpty ? null : refCtrl.text.trim(),
                    },
                    key,
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Payment of \$${amt.toStringAsFixed(2)} collected ($method).');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Payment failed: $e', isError: true);
                }
              },
              child: const Text('Collect Payment'),
            ),
          ],
        ),
      ),
    );
    amountCtrl.dispose();
    refCtrl.dispose();
  }

  Future<void> _discountDialog(Map<String, dynamic> invoice) async {
    final amtCtrl = TextEditingController(text: '10.00');
    await showDialog<void>(
      context: context,
      builder: (dCtx) => AlertDialog(
        title: Text('Apply Discount — ${invoice['invoiceNumber']}'),
        content: TextField(
          controller: amtCtrl,
          keyboardType: const TextInputType.numberWithOptions(decimal: true),
          decoration: const InputDecoration(labelText: 'Discount Amount (\$)', isDense: true),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
          FilledButton(
            onPressed: () async {
              final amt = double.tryParse(amtCtrl.text.trim()) ?? -1;
              if (amt < 0) return;
              try {
                await ref.read(erpApiServiceProvider).applyInvoiceDiscount(invoice['id'].toString(), amt);
                if (dCtx.mounted) Navigator.pop(dCtx);
                if (mounted) {
                  showErpSnack(context, 'Discount applied.');
                  _loadAll();
                }
              } catch (e) {
                if (dCtx.mounted) showErpSnack(dCtx, 'Discount failed: $e', isError: true);
              }
            },
            child: const Text('Apply'),
          ),
        ],
      ),
    );
    amtCtrl.dispose();
  }

  Future<void> _refundDialog(Map<String, dynamic> invoice) async {
    final paid = (invoice['paidAmount'] as num?)?.toDouble() ?? 0;
    final amtCtrl = TextEditingController(text: paid.toStringAsFixed(2));
    String method = 'CASH';

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Refund — ${invoice['invoiceNumber']}'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: amtCtrl,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                decoration: InputDecoration(
                  labelText: 'Refund Amount (Max \$${paid.toStringAsFixed(2)})',
                  isDense: true,
                ),
              ),
              const SizedBox(height: 8),
              DropdownButtonFormField<String>(
                value: method,
                decoration: const InputDecoration(labelText: 'Refund Method', isDense: true),
                items: const [
                  DropdownMenuItem(value: 'CASH', child: Text('CASH')),
                  DropdownMenuItem(value: 'CARD', child: Text('CARD')),
                  DropdownMenuItem(value: 'BANK_TRANSFER', child: Text('BANK_TRANSFER')),
                ],
                onChanged: (v) => setD(() => method = v ?? 'CASH'),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                final amt = double.tryParse(amtCtrl.text.trim()) ?? 0;
                if (amt <= 0) return;
                try {
                  final key = DioClient.newIdempotencyKey('RFD');
                  await ref.read(erpApiServiceProvider).refundInvoicePayment(
                    invoice['id'].toString(),
                    {'amount': amt, 'paymentMethod': method},
                    key,
                  );
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Refund of \$${amt.toStringAsFixed(2)} processed.');
                    _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, 'Refund failed: $e', isError: true);
                }
              },
              child: const Text('Process Refund'),
            ),
          ],
        ),
      ),
    );
    amtCtrl.dispose();
  }

  Future<void> _openShift() async {
    final fl = double.tryParse(_floatCtrl.text.trim()) ?? 0;
    try {
      final branchId = ref.read(erpContextProvider).activeBranchId;
      final shift = await ref.read(erpApiServiceProvider).openCashierShift(fl, branchId: branchId);
      if (!mounted) return;
      setState(() {
        _activeShift = shift;
        _countedCtrl.text = ((shift['expectedCash'] as num?)?.toDouble() ?? fl).toStringAsFixed(2);
      });
      showErpSnack(context, 'Cashier shift opened with \$${fl.toStringAsFixed(2)} float.');
    } catch (e) {
      if (mounted) showErpSnack(context, 'Open shift failed: $e', isError: true);
    }
  }

  Future<void> _closeShift() async {
    if (_activeShift == null) return;
    final counted = double.tryParse(_countedCtrl.text.trim()) ?? 0;
    try {
      final closed = await ref.read(erpApiServiceProvider).closeCashierShift(
            _activeShift!['id'].toString(),
            counted,
          );
      if (!mounted) return;
      final variance = (closed['variance'] as num?)?.toDouble() ?? 0;
      setState(() {
        _lastClosedShift = closed;
        _activeShift = null;
      });
      showErpSnack(
        context,
        'Shift closed. Variance: ${variance >= 0 ? '+' : ''}\$${variance.toStringAsFixed(2)}',
      );
    } catch (e) {
      if (mounted) showErpSnack(context, 'Close shift failed: $e', isError: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('ERP Billing & Cashier'),
        actions: [
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _loadAll),
        ],
        bottom: TabBar(
          controller: _tabController,
          tabs: const [
            Tab(icon: Icon(Icons.receipt_long_outlined), text: 'Invoices'),
            Tab(icon: Icon(Icons.price_change_outlined), text: 'Tariffs'),
            Tab(icon: Icon(Icons.point_of_sale_outlined), text: 'Shifts'),
          ],
        ),
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _openCreateInvoiceModal,
        icon: const Icon(Icons.add_rounded),
        label: const Text('Invoice'),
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
                _buildInvoicesTab(),
                _buildChargeMasterTab(),
                _buildShiftsTab(),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildInvoicesTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_invoices.isEmpty) {
      return const ErpEmptyState(
        icon: Icons.receipt_long_outlined,
        message: 'No ERP invoices yet. Tap "Invoice" to create one.',
      );
    }
    return RefreshIndicator(
      onRefresh: _loadAll,
      child: ListView.builder(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 84),
        itemCount: _invoices.length,
        itemBuilder: (context, idx) {
          final inv = _invoices[idx];
          final status = (inv['status'] ?? 'PENDING').toString().toUpperCase();
          final total = (inv['totalAmount'] as num?)?.toDouble() ?? 0;
          final paid = (inv['paidAmount'] as num?)?.toDouble() ?? 0;
          final due = (inv['balanceDue'] as num?)?.toDouble() ?? 0;
          final lines = (inv['lines'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? const [];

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
                          '${inv['invoiceNumber'] ?? 'INV'}',
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
                        ),
                      ),
                      ErpStatusChip(status: status),
                    ],
                  ),
                  const SizedBox(height: 6),
                  Text(
                    'Total: \$${total.toStringAsFixed(2)} · Paid: \$${paid.toStringAsFixed(2)} · Due: \$${due.toStringAsFixed(2)}',
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12),
                  ),
                  if (lines.isNotEmpty) ...[
                    const SizedBox(height: 6),
                    ...lines.take(3).map(
                          (l) => Text(
                            '• ${l['description']} × ${l['quantity']} = \$${l['lineTotal']}',
                            style: const TextStyle(fontSize: 11, color: AppColors.textSecondary),
                          ),
                        ),
                  ],
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      if (due > 0 && status != 'PAID' && status != 'VOID')
                        FilledButton.tonalIcon(
                          onPressed: () => _collectPaymentDialog(inv),
                          icon: const Icon(Icons.payments_outlined, size: 16),
                          label: const Text('Collect'),
                        ),
                      if (status != 'PAID' && status != 'VOID')
                        OutlinedButton.icon(
                          onPressed: () => _discountDialog(inv),
                          icon: const Icon(Icons.percent_rounded, size: 16),
                          label: const Text('Discount'),
                        ),
                      if (paid > 0)
                        OutlinedButton.icon(
                          onPressed: () => _refundDialog(inv),
                          icon: const Icon(Icons.undo_rounded, size: 16),
                          label: const Text('Refund'),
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

  Widget _buildChargeMasterTab() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    final filtered = _chargeMaster.where((c) {
      if (_chargeQuery.trim().isEmpty) return true;
      final q = _chargeQuery.toLowerCase();
      return '${c['itemCode']} ${c['name']} ${c['serviceCategory']}'
          .toLowerCase()
          .contains(q);
    }).toList();

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
          child: TextField(
            decoration: InputDecoration(
              hintText: 'Search tariff code, service, or category...',
              prefixIcon: const Icon(Icons.search),
              isDense: true,
              border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
            ),
            onChanged: (v) => setState(() => _chargeQuery = v),
          ),
        ),
        Expanded(
          child: filtered.isEmpty
              ? const ErpEmptyState(icon: Icons.price_change_outlined, message: 'No matching charge master items.')
              : ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 4, 16, 84),
                  itemCount: filtered.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, idx) {
                    final c = filtered[idx];
                    return ListTile(
                      title: Text('${c['itemCode']} — ${c['name']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                      subtitle: Text('${c['serviceCategory']} · CPT: ${c['cptCode'] ?? '-'} · Tax ${c['taxRatePct']}%'),
                      trailing: Text(
                        '\$${c['unitPrice']}',
                        style: const TextStyle(fontWeight: FontWeight.w800, color: AppColors.primary),
                      ),
                    );
                  },
                ),
        ),
      ],
    );
  }

  Widget _buildShiftsTab() {
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        if (_activeShift == null)
          Card(
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Text('Open Cashier Shift', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800)),
                  const SizedBox(height: 6),
                  const Text(
                    'Opening a shift automatically tracks all CASH invoice collections made during this session.',
                    style: TextStyle(fontSize: 12, color: AppColors.textSecondary),
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    controller: _floatCtrl,
                    keyboardType: const TextInputType.numberWithOptions(decimal: true),
                    decoration: const InputDecoration(labelText: 'Opening Cash Float (\$)', isDense: true),
                  ),
                  const SizedBox(height: 14),
                  FilledButton.icon(
                    onPressed: _openShift,
                    icon: const Icon(Icons.lock_open_rounded),
                    label: const Text('Open Cashier Shift'),
                  ),
                ],
              ),
            ),
          )
        else
          Card(
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Row(
                    children: [
                      const Expanded(
                        child: Text('Active Cashier Shift', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800)),
                      ),
                      const ErpStatusChip(status: 'OPEN'),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Text('Shift ID: ${_activeShift!['id']}'),
                  Text('Opening Float: \$${_activeShift!['openingFloat']}'),
                  Text('Expected Cash: \$${_activeShift!['expectedCash']}'),
                  const SizedBox(height: 12),
                  TextField(
                    controller: _countedCtrl,
                    keyboardType: const TextInputType.numberWithOptions(decimal: true),
                    decoration: const InputDecoration(labelText: 'Physical Counted Cash (\$)', isDense: true),
                  ),
                  const SizedBox(height: 14),
                  FilledButton.icon(
                    onPressed: _closeShift,
                    icon: const Icon(Icons.lock_rounded),
                    label: const Text('Close & Reconcile Shift'),
                  ),
                ],
              ),
            ),
          ),
        if (_lastClosedShift != null) ...[
          const SizedBox(height: 14),
          Card(
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Row(
                    children: [
                      Expanded(
                        child: Text('Last Reconciled Shift', style: TextStyle(fontWeight: FontWeight.w800)),
                      ),
                      ErpStatusChip(status: 'COMPLETED'),
                    ],
                  ),
                  const SizedBox(height: 6),
                  Text('Expected Cash: \$${_lastClosedShift!['expectedCash']}'),
                  Text('Counted Cash: \$${_lastClosedShift!['countedCash']}'),
                  Text('Variance: \$${_lastClosedShift!['variance']}'),
                ],
              ),
            ),
          ),
        ],
      ],
    );
  }
}
