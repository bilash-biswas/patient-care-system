import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class _ErpModuleTile {
  final String title;
  final String subtitle;
  final String route;
  final IconData icon;
  final Color color;
  final String? permission;

  const _ErpModuleTile({
    required this.title,
    required this.subtitle,
    required this.route,
    required this.icon,
    required this.color,
    this.permission,
  });
}

const List<_ErpModuleTile> _erpModules = [
  _ErpModuleTile(
    title: 'Patient MPI',
    subtitle: 'Global MRN, Allergies & Consents',
    route: '/erp/patients',
    icon: Icons.badge_outlined,
    color: AppColors.primary,
    permission: 'patients.mpi.read',
  ),
  _ErpModuleTile(
    title: 'OPD Live Queue',
    subtitle: 'SignalR Queue, Check-In & Slots',
    route: '/erp/opd',
    icon: Icons.confirmation_number_outlined,
    color: Color(0xFF0284C7),
    permission: 'opd.queue.read',
  ),
  _ErpModuleTile(
    title: 'Clinical EMR',
    subtitle: 'Vitals BMI, SOAP Notes & e-Rx',
    route: '/erp/clinical',
    icon: Icons.assignment_outlined,
    color: Color(0xFF4F46E5),
    permission: 'clinical.encounter.read',
  ),
  _ErpModuleTile(
    title: 'IPD & eMAR',
    subtitle: 'Bed Census, Transfers & Chart',
    route: '/erp/ipd',
    icon: Icons.bed_outlined,
    color: Color(0xFF0D9488),
    permission: 'ipd.ward.read',
  ),
  _ErpModuleTile(
    title: 'Emergency (ER)',
    subtitle: 'ESI 1-5 Triage & Rapid Arrival',
    route: '/erp/emergency',
    icon: Icons.emergency_outlined,
    color: AppColors.error,
    permission: 'er.visit.read',
  ),
  _ErpModuleTile(
    title: 'Laboratory LIS',
    subtitle: 'LOINC Orders, Samples & Results',
    route: '/erp/laboratory',
    icon: Icons.biotech_outlined,
    color: Color(0xFF7C3AED),
    permission: 'lab.order.read',
  ),
  _ErpModuleTile(
    title: 'Radiology PACS',
    subtitle: 'DICOM Orders & Reports',
    route: '/erp/radiology',
    icon: Icons.medical_information_outlined,
    color: Color(0xFF2563EB),
    permission: 'radiology.order.read',
  ),
  _ErpModuleTile(
    title: 'Pharmacy FEFO',
    subtitle: 'Batch Dispense, Alerts & Refills',
    route: '/erp/pharmacy',
    icon: Icons.medication_outlined,
    color: Color(0xFF059669),
    permission: 'pharmacy.formulary.read',
  ),
  _ErpModuleTile(
    title: 'ERP Billing',
    subtitle: 'Invoices, Payments & Shifts',
    route: '/erp/billing',
    icon: Icons.receipt_long_outlined,
    color: Color(0xFFD97706),
    permission: 'billing.invoice.read',
  ),
];

class ErpHubScreen extends ConsumerStatefulWidget {
  const ErpHubScreen({super.key});

  @override
  ConsumerState<ErpHubScreen> createState() => _ErpHubScreenState();
}

class _ErpHubScreenState extends ConsumerState<ErpHubScreen> {
  bool _loading = true;
  int _mpiCount = 0;
  int _occupiedBeds = 0;
  int _totalBeds = 0;
  int _erActive = 0;
  int _pharmacyAlerts = 0;

  @override
  void initState() {
    super.initState();
    Future.microtask(_loadTelemetry);
  }

  Future<void> _loadTelemetry() async {
    setState(() => _loading = true);
    await ref.read(erpContextProvider.notifier).loadContext();
    final api = ref.read(erpApiServiceProvider);

    int mpi = 0;
    int occ = 0;
    int tot = 0;
    int er = 0;
    int pharm = 0;

    await Future.wait([
      api.searchPatientsMpi(pageSize: 1).then((r) => mpi = r.totalCount).catchError((_) => 0),
      api.getIpdCensus().then((rows) {
        for (final row in rows) {
          tot += (row['totalBeds'] as num?)?.toInt() ?? 0;
          occ += (row['occupiedBeds'] as num?)?.toInt() ?? 0;
        }
      }).catchError((_) {}),
      api.getErTrackingBoard().then((rows) => er = rows.length).catchError((_) => 0),
      api.getPharmacyAlerts().then((data) {
        pharm = ((data['lowStockCount'] as num?)?.toInt() ?? 0) +
            ((data['nearExpiryCount'] as num?)?.toInt() ?? 0) +
            ((data['expiredCount'] as num?)?.toInt() ?? 0);
      }).catchError((_) {}),
    ]);

    if (!mounted) return;
    setState(() {
      _mpiCount = mpi;
      _occupiedBeds = occ;
      _totalBeds = tot;
      _erActive = er;
      _pharmacyAlerts = pharm;
      _loading = false;
    });
  }

  @override
  Widget build(BuildContext context) {
    final user = ref.watch(currentUserProvider);
    final erp = ref.watch(erpContextProvider);
    final isDark = Theme.of(context).brightness == Brightness.dark;

    final visibleModules = _erpModules
        .where((m) => erp.hasPermission(m.permission, userRole: user?.role))
        .toList();

    final occPct = _totalBeds > 0 ? '${((_occupiedBeds * 100) / _totalBeds).toStringAsFixed(0)}%' : '0%';

    return Scaffold(
      appBar: AppBar(
        title: const Text('Hospital ERP Hub'),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: _loadTelemetry,
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _loadTelemetry,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            ErpBranchSwitcherBar(onBranchChanged: _loadTelemetry),
            const SizedBox(height: 16),
            if (_loading)
              const LinearProgressIndicator(minHeight: 3)
            else
              SingleChildScrollView(
                scrollDirection: Axis.horizontal,
                child: Row(
                  children: [
                    ErpKpiCard(
                      label: 'Global MPI',
                      value: '$_mpiCount',
                      sublabel: 'Enterprise patients',
                      icon: Icons.people_alt_outlined,
                      color: AppColors.primary,
                    ),
                    const SizedBox(width: 12),
                    ErpKpiCard(
                      label: 'IPD Occupancy',
                      value: occPct,
                      sublabel: '$_occupiedBeds / $_totalBeds beds',
                      icon: Icons.bed_outlined,
                      color: AppColors.info,
                    ),
                    const SizedBox(width: 12),
                    ErpKpiCard(
                      label: 'Active ER',
                      value: '$_erActive',
                      sublabel: 'ESI triage board',
                      icon: Icons.emergency_outlined,
                      color: _erActive > 0 ? AppColors.error : AppColors.success,
                    ),
                    const SizedBox(width: 12),
                    ErpKpiCard(
                      label: 'Pharmacy Alerts',
                      value: '$_pharmacyAlerts',
                      sublabel: 'Low stock / expiry',
                      icon: Icons.warning_amber_rounded,
                      color: _pharmacyAlerts > 0 ? AppColors.warning : AppColors.success,
                    ),
                  ],
                ),
              ),
            const SizedBox(height: 20),
            Text(
              'Clinical & Patient ERP Workspaces (${visibleModules.length})',
              style: TextStyle(
                fontSize: 15,
                fontWeight: FontWeight.w800,
                color: isDark ? AppColors.textPrimaryDark : AppColors.textPrimary,
              ),
            ),
            const SizedBox(height: 12),
            if (visibleModules.isEmpty)
              const ErpEmptyState(
                icon: Icons.lock_outline,
                message: 'No Hospital ERP module permissions assigned to this role on the active branch.',
              )
            else
              GridView.builder(
                shrinkWrap: true,
                physics: const NeverScrollableScrollPhysics(),
                gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                  crossAxisCount: 2,
                  mainAxisSpacing: 12,
                  crossAxisSpacing: 12,
                  childAspectRatio: 1.18,
                ),
                itemCount: visibleModules.length,
                itemBuilder: (context, idx) {
                  final mod = visibleModules[idx];
                  return InkWell(
                    onTap: () => context.push(mod.route),
                    borderRadius: BorderRadius.circular(20),
                    child: Container(
                      padding: const EdgeInsets.all(14),
                      decoration: BoxDecoration(
                        color: isDark ? AppColors.surfaceDark : AppColors.surface,
                        borderRadius: BorderRadius.circular(20),
                        border: Border.all(
                          color: isDark ? AppColors.borderDark : AppColors.border,
                        ),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Container(
                            padding: const EdgeInsets.all(9),
                            decoration: BoxDecoration(
                              color: mod.color.withValues(alpha: 0.12),
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Icon(mod.icon, color: mod.color, size: 22),
                          ),
                          const Spacer(),
                          Text(
                            mod.title,
                            style: TextStyle(
                              fontSize: 14,
                              fontWeight: FontWeight.w800,
                              color: isDark ? AppColors.textPrimaryDark : AppColors.textPrimary,
                            ),
                          ),
                          const SizedBox(height: 3),
                          Text(
                            mod.subtitle,
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 11,
                              color: isDark ? AppColors.textSecondaryDark : AppColors.textSecondary,
                            ),
                          ),
                        ],
                      ),
                    ),
                  );
                },
              ),
          ],
        ),
      ),
    );
  }
}
