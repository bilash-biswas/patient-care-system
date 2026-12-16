import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';

class PickedMpiPatient {
  final String id;
  final String mrn;
  final String firstName;
  final String lastName;
  final String gender;
  final String dateOfBirth;

  const PickedMpiPatient({
    required this.id,
    required this.mrn,
    required this.firstName,
    required this.lastName,
    required this.gender,
    required this.dateOfBirth,
  });

  String get fullName => '$firstName $lastName'.trim();

  factory PickedMpiPatient.fromJson(Map<String, dynamic> json) {
    return PickedMpiPatient(
      id: (json['id'] ?? '').toString(),
      mrn: (json['mrn'] ?? '').toString(),
      firstName: (json['firstName'] ?? '').toString(),
      lastName: (json['lastName'] ?? '').toString(),
      gender: (json['gender'] ?? '').toString(),
      dateOfBirth: (json['dateOfBirth'] ?? '').toString(),
    );
  }
}

class ErpBranchSwitcherBar extends ConsumerWidget {
  final VoidCallback? onBranchChanged;

  const ErpBranchSwitcherBar({super.key, this.onBranchChanged});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final erp = ref.watch(erpContextProvider);
    final isDark = Theme.of(context).brightness == Brightness.dark;
    if (erp.branches.isEmpty) {
      return const SizedBox.shrink();
    }

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
      decoration: BoxDecoration(
        color: isDark
            ? AppColors.primary.withValues(alpha: 0.16)
            : AppColors.primary.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(
          color: AppColors.primary.withValues(alpha: 0.35),
        ),
      ),
      child: Row(
        children: [
          const Icon(Icons.apartment_rounded, size: 18, color: AppColors.primary),
          const SizedBox(width: 8),
          Expanded(
            child: DropdownButtonHideUnderline(
              child: DropdownButton<String>(
                isDense: true,
                isExpanded: true,
                value: erp.activeBranch?.id,
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w700,
                  color: isDark ? AppColors.textPrimaryDark : AppColors.textPrimary,
                ),
                dropdownColor: isDark ? AppColors.surfaceDark : AppColors.surface,
                items: erp.branches
                    .map(
                      (b) => DropdownMenuItem<String>(
                        value: b.id,
                        child: Text(
                          '${b.code} — ${b.name}',
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    )
                    .toList(),
                onChanged: (val) async {
                  if (val == null) return;
                  await ref.read(erpContextProvider.notifier).selectBranch(val);
                  onBranchChanged?.call();
                },
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class ErpStatusChip extends StatelessWidget {
  final String status;

  const ErpStatusChip({super.key, required this.status});

  Color _toneColor() {
    final norm = status.toUpperCase();
    if (const {
      'PAID',
      'COMPLETED',
      'VERIFIED',
      'FINALIZED',
      'APPROVED',
      'SETTLED',
      'OPERATIONAL',
      'AVAILABLE',
      'NORMAL',
      'DISPENSED',
      'RECEIVED',
      'POSTED',
      'BALANCED',
      'ACTIVE',
      'SIGNED',
    }.contains(norm)) {
      return AppColors.success;
    }
    if (const {
      'CRITICAL_HIGH',
      'CRITICAL_LOW',
      'CRITICAL',
      'EXPIRED',
      'DENIED',
      'REJECTED',
      'VOID',
      'CANCELLED',
      'ESI-1',
      'ESI 1',
      'STAT',
      'SEVERE',
    }.contains(norm)) {
      return AppColors.error;
    }
    if (const {
      'PENDING',
      'PENDING_PAYMENT',
      'PARTIALLY_PAID',
      'CLEANING',
      'NEAR_EXPIRY',
      'LOW_STOCK',
      'HIGH',
      'LOW',
      'URGENT',
      'ESI-2',
      'ESI 2',
      'ESI-3',
      'ESI 3',
      'WAITING',
      'DRAFT',
      'OPEN',
      'MODERATE',
    }.contains(norm)) {
      return AppColors.warning;
    }
    return AppColors.info;
  }

  @override
  Widget build(BuildContext context) {
    final color = _toneColor();
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.14),
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: color.withValues(alpha: 0.35)),
      ),
      child: Text(
        status.replaceAll('_', ' ').toUpperCase(),
        style: TextStyle(
          color: color,
          fontSize: 10,
          fontWeight: FontWeight.w800,
          letterSpacing: 0.3,
        ),
      ),
    );
  }
}

class ErpKpiCard extends StatelessWidget {
  final String label;
  final String value;
  final String? sublabel;
  final IconData icon;
  final Color color;

  const ErpKpiCard({
    super.key,
    required this.label,
    required this.value,
    this.sublabel,
    required this.icon,
    required this.color,
  });

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Container(
      width: 156,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: isDark ? AppColors.surfaceDark : AppColors.surface,
        borderRadius: BorderRadius.circular(18),
        border: Border.all(
          color: isDark ? AppColors.borderDark : AppColors.border,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            padding: const EdgeInsets.all(7),
            decoration: BoxDecoration(
              color: color.withValues(alpha: 0.12),
              borderRadius: BorderRadius.circular(10),
            ),
            child: Icon(icon, size: 18, color: color),
          ),
          const SizedBox(height: 10),
          Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 20,
              fontWeight: FontWeight.w900,
              color: isDark ? AppColors.textPrimaryDark : AppColors.textPrimary,
            ),
          ),
          const SizedBox(height: 2),
          Text(
            label,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 11,
              fontWeight: FontWeight.w700,
              color: isDark ? AppColors.textSecondaryDark : AppColors.textSecondary,
            ),
          ),
          if (sublabel != null) ...[
            const SizedBox(height: 2),
            Text(
              sublabel!,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 10,
                color: (isDark ? AppColors.textSecondaryDark : AppColors.textSecondary)
                    .withValues(alpha: 0.8),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class ErpEmptyState extends StatelessWidget {
  final IconData icon;
  final String message;

  const ErpEmptyState({
    super.key,
    required this.icon,
    required this.message,
  });

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(28),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              icon,
              size: 42,
              color: (isDark ? AppColors.textSecondaryDark : AppColors.textSecondary)
                  .withValues(alpha: 0.45),
            ),
            const SizedBox(height: 10),
            Text(
              message,
              textAlign: TextAlign.center,
              style: TextStyle(
                fontSize: 13,
                fontWeight: FontWeight.w600,
                color: isDark ? AppColors.textSecondaryDark : AppColors.textSecondary,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class ErpHubLauncherCard extends ConsumerWidget {
  const ErpHubLauncherCard({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final erp = ref.watch(erpContextProvider);
    return InkWell(
      onTap: () => context.push('/erp'),
      borderRadius: BorderRadius.circular(22),
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.all(18),
        decoration: BoxDecoration(
          gradient: const LinearGradient(
            colors: [AppColors.primaryDark, AppColors.secondary],
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
          ),
          borderRadius: BorderRadius.circular(22),
          boxShadow: [
            BoxShadow(
              color: AppColors.primary.withValues(alpha: 0.25),
              blurRadius: 14,
              offset: const Offset(0, 6),
            ),
          ],
        ),
        child: Row(
          children: [
            Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: Colors.white.withValues(alpha: 0.16),
                borderRadius: BorderRadius.circular(14),
              ),
              child: const Icon(Icons.local_hospital_rounded, color: Colors.white, size: 26),
            ),
            const SizedBox(width: 14),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Text(
                    'Hospital ERP Companion',
                    style: TextStyle(
                      color: Colors.white,
                      fontSize: 15,
                      fontWeight: FontWeight.w900,
                    ),
                  ),
                  const SizedBox(height: 3),
                  Text(
                    erp.activeBranch != null
                        ? '${erp.activeBranch!.code} · MPI, OPD Queue, EMR, IPD, ER, Lab, Rad, Pharmacy & Billing'
                        : 'Global MPI, Live OPD Queue, EMR, IPD, ER, Lab, Pharmacy & Billing',
                    style: TextStyle(
                      color: Colors.white.withValues(alpha: 0.85),
                      fontSize: 11,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ),
            ),
            const Icon(Icons.arrow_forward_ios_rounded, color: Colors.white, size: 16),
          ],
        ),
      ),
    );
  }
}

Future<PickedMpiPatient?> showErpPatientPicker(
  BuildContext context,
  WidgetRef ref,
) async {
  final erpApi = ref.read(erpApiServiceProvider);
  return showModalBottomSheet<PickedMpiPatient>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
    ),
    builder: (ctx) => _PatientPickerSheet(erpApi: erpApi),
  );
}

class _PatientPickerSheet extends StatefulWidget {
  final dynamic erpApi;

  const _PatientPickerSheet({required this.erpApi});

  @override
  State<_PatientPickerSheet> createState() => _PatientPickerSheetState();
}

class _PatientPickerSheetState extends State<_PatientPickerSheet> {
  final _searchCtrl = TextEditingController();
  List<PickedMpiPatient> _patients = const [];
  bool _loading = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load([String? q]) async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final res = await widget.erpApi.searchPatientsMpi(search: q, pageSize: 20);
      if (!mounted) return;
      setState(() {
        _patients = (res.items as List<Map<String, dynamic>>)
            .map(PickedMpiPatient.fromJson)
            .toList();
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.toString();
        _loading = false;
      });
    }
  }

  @override
  void dispose() {
    _searchCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.only(
        left: 16,
        right: 16,
        top: 16,
        bottom: MediaQuery.of(context).viewInsets.bottom + 16,
      ),
      child: SizedBox(
        height: MediaQuery.of(context).size.height * 0.65,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Expanded(
                  child: Text(
                    'Select Global MPI Patient',
                    style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                  ),
                ),
                TextButton.icon(
                  onPressed: () {
                    Navigator.of(context).pop();
                    context.push('/erp/patients');
                  },
                  icon: const Icon(Icons.person_add_alt_1, size: 16),
                  label: const Text('Register MPI'),
                ),
              ],
            ),
            const SizedBox(height: 10),
            TextField(
              controller: _searchCtrl,
              decoration: InputDecoration(
                hintText: 'Search by MRN, name, or phone...',
                prefixIcon: const Icon(Icons.search),
                suffixIcon: IconButton(
                  icon: const Icon(Icons.arrow_forward),
                  onPressed: () => _load(_searchCtrl.text),
                ),
                border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
                isDense: true,
              ),
              onSubmitted: _load,
            ),
            const SizedBox(height: 12),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Text(_error!, style: const TextStyle(color: AppColors.error, fontSize: 12)),
              ),
            Expanded(
              child: _loading
                  ? const Center(child: CircularProgressIndicator())
                  : _patients.isEmpty
                      ? const ErpEmptyState(
                          icon: Icons.person_search_rounded,
                          message: 'No Global MPI patients found. Tap "Register MPI" to enroll one.',
                        )
                      : ListView.separated(
                          itemCount: _patients.length,
                          separatorBuilder: (_, __) => const Divider(height: 1),
                          itemBuilder: (_, idx) {
                            final p = _patients[idx];
                            return ListTile(
                              leading: CircleAvatar(
                                backgroundColor: AppColors.primary.withValues(alpha: 0.12),
                                child: const Icon(Icons.person, color: AppColors.primary),
                              ),
                              title: Text(p.fullName, style: const TextStyle(fontWeight: FontWeight.w700)),
                              subtitle: Text('${p.mrn} · ${p.gender} · DOB ${p.dateOfBirth}'),
                              onTap: () => Navigator.of(context).pop(p),
                            );
                          },
                        ),
            ),
          ],
        ),
      ),
    );
  }
}

void showErpSnack(BuildContext context, String message, {bool isError = false}) {
  ScaffoldMessenger.of(context).showSnackBar(
    SnackBar(
      content: Text(message),
      backgroundColor: isError ? AppColors.error : AppColors.primaryDark,
      behavior: SnackBarBehavior.floating,
    ),
  );
}
