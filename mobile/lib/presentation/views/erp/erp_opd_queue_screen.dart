import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/core/services/opd_queue_signalr_service.dart';
import 'package:patient_management_app/data/datasources/local/shared_prefs.dart';
import 'package:patient_management_app/injection_container.dart';
import 'package:patient_management_app/presentation/providers/erp_context_provider.dart';
import 'package:patient_management_app/presentation/theme/app_colors.dart';
import 'package:patient_management_app/presentation/widgets/erp/erp_widgets.dart';

class ErpOpdQueueScreen extends ConsumerStatefulWidget {
  const ErpOpdQueueScreen({super.key});

  @override
  ConsumerState<ErpOpdQueueScreen> createState() => _ErpOpdQueueScreenState();
}

class _ErpOpdQueueScreenState extends ConsumerState<ErpOpdQueueScreen> {
  final OpdQueueSignalRService _signalR = OpdQueueSignalRService();
  List<Map<String, dynamic>> _departments = const [];
  List<Map<String, dynamic>> _staff = const [];
  List<Map<String, dynamic>> _queue = const [];
  List<Map<String, dynamic>> _appointments = const [];
  String? _selectedDeptId;
  String _roomLabel = 'Room 101';
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    Future.microtask(_loadAll);
  }

  @override
  void dispose() {
    _signalR.disconnect();
    super.dispose();
  }

  Future<void> _loadAll() async {
    setState(() => _loading = true);
    try {
      final api = ref.read(erpApiServiceProvider);
      final branchId = ref.read(erpContextProvider).activeBranchId;

      if (branchId != null && branchId.isNotEmpty) {
        _departments = await api.getDepartments(branchId).catchError((_) => <Map<String, dynamic>>[]);
        if (_departments.isNotEmpty &&
            (_selectedDeptId == null || !_departments.any((d) => d['id'].toString() == _selectedDeptId))) {
          _selectedDeptId = _departments.first['id'].toString();
        }
      }

      final results = await Future.wait([
        api.getOpdQueueBoard(departmentId: _selectedDeptId),
        api.getOpdAppointments(pageSize: 40),
        api.getStaff(branchId: branchId).catchError((_) => <Map<String, dynamic>>[]),
      ]);

      if (!mounted) return;
      setState(() {
        _queue = results[0];
        _appointments = results[1];
        _staff = results[2];
        _loading = false;
      });

      if (branchId != null && _selectedDeptId != null) {
        final token = await sl<SharedPrefs>().getString('token');
        if (token != null && token.isNotEmpty && mounted) {
          await _signalR.subscribeDepartmentBoard(
            token: token,
            branchId: branchId,
            departmentId: _selectedDeptId!,
            onQueueUpdated: () {
              if (mounted) _refreshBoardOnly();
            },
            onTokenCalled: (tok, room) {
              if (mounted) {
                showErpSnack(context, 'Now Calling Token $tok -> $room');
              }
            },
          );
        }
      }
    } catch (e) {
      if (!mounted) return;
      setState(() => _loading = false);
      showErpSnack(context, 'OPD load error: $e', isError: true);
    }
  }

  Future<void> _refreshBoardOnly() async {
    try {
      final q = await ref.read(erpApiServiceProvider).getOpdQueueBoard(departmentId: _selectedDeptId);
      if (mounted) setState(() => _queue = q);
    } catch (_) {}
  }

  Future<void> _openCheckInModal() async {
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;
    int priority = 3;

    await showDialog<void>(
      context: context,
      builder: (dCtx) => StatefulBuilder(
        builder: (dCtx, setD) => AlertDialog(
          title: Text('Check In ${patient.fullName}'),
          content: DropdownButtonFormField<int>(
            value: priority,
            decoration: const InputDecoration(labelText: 'Queue Priority', isDense: true),
            items: const [
              DropdownMenuItem(value: 1, child: Text('P1 — Emergency / Critical')),
              DropdownMenuItem(value: 2, child: Text('P2 — Senior / Urgent')),
              DropdownMenuItem(value: 3, child: Text('P3 — Standard Walk-In')),
            ],
            onChanged: (v) => setD(() => priority = v ?? 3),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dCtx), child: const Text('Cancel')),
            FilledButton(
              onPressed: () async {
                if (_selectedDeptId == null) return;
                try {
                  final tok = await ref.read(erpApiServiceProvider).checkInOpdQueue({
                    'branchId': ref.read(erpContextProvider).activeBranchId,
                    'departmentId': _selectedDeptId,
                    'patientId': patient.id,
                    'priority': priority,
                  });
                  if (dCtx.mounted) Navigator.pop(dCtx);
                  if (mounted) {
                    showErpSnack(context, 'Issued Token ${tok['tokenNumber'] ?? ''}');
                    await _loadAll();
                  }
                } catch (e) {
                  if (dCtx.mounted) showErpSnack(dCtx, '$e', isError: true);
                }
              },
              child: const Text('Issue Token'),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _openBookAppointmentModal() async {
    final patient = await showErpPatientPicker(context, ref);
    if (patient == null || !mounted) return;

    final dateCtrl = TextEditingController(text: DateTime.now().toIso8601String().substring(0, 10));
    final startCtrl = TextEditingController(text: '09:00:00');
    final endCtrl = TextEditingController(text: '09:30:00');
    final complaintCtrl = TextEditingController();
    String? doctorStaffId = _staff.isNotEmpty ? _staff.first['id'].toString() : null;
    String visitType = 'NEW';
    List<Map<String, dynamic>> slots = const [];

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
                  'Book OPD Visit — ${patient.fullName}',
                  style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                ),
                const SizedBox(height: 12),
                if (_staff.isNotEmpty)
                  DropdownButtonFormField<String>(
                    value: doctorStaffId,
                    decoration: const InputDecoration(labelText: 'Doctor Staff', isDense: true),
                    items: _staff
                        .map((s) => DropdownMenuItem(
                              value: s['id'].toString(),
                              child: Text('${s['employeeCode']} — ${s['designation']}'),
                            ))
                        .toList(),
                    onChanged: (v) => setM(() => doctorStaffId = v),
                  ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: dateCtrl,
                        decoration: const InputDecoration(labelText: 'Date (YYYY-MM-DD)', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    OutlinedButton(
                      onPressed: () async {
                        if (doctorStaffId == null) return;
                        try {
                          final fetched = await ref
                              .read(erpApiServiceProvider)
                              .getDoctorAvailableSlots(doctorStaffId!, dateCtrl.text.trim());
                          setM(() => slots = fetched);
                        } catch (_) {}
                      },
                      child: const Text('Slots'),
                    ),
                  ],
                ),
                if (slots.isNotEmpty) ...[
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: slots.take(8).map((sl) {
                      final avail = sl['isAvailable'] == true;
                      return ActionChip(
                        label: Text(
                          '${sl['startTime'].toString().substring(0, 5)}-${sl['endTime'].toString().substring(0, 5)}',
                          style: const TextStyle(fontSize: 11),
                        ),
                        onPressed: avail
                            ? () {
                                startCtrl.text = sl['startTime'].toString();
                                endCtrl.text = sl['endTime'].toString();
                              }
                            : null,
                      );
                    }).toList(),
                  ),
                ],
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: startCtrl,
                        decoration: const InputDecoration(labelText: 'Start (HH:mm:ss)', isDense: true),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: endCtrl,
                        decoration: const InputDecoration(labelText: 'End (HH:mm:ss)', isDense: true),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                DropdownButtonFormField<String>(
                  value: visitType,
                  decoration: const InputDecoration(labelText: 'Visit Type', isDense: true),
                  items: const ['NEW', 'FOLLOW_UP', 'WALK_IN', 'TELEHEALTH']
                      .map((v) => DropdownMenuItem(value: v, child: Text(v)))
                      .toList(),
                  onChanged: (v) => setM(() => visitType = v ?? 'NEW'),
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: complaintCtrl,
                  decoration: const InputDecoration(labelText: 'Chief Complaint', isDense: true),
                ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: () async {
                    if (_selectedDeptId == null || doctorStaffId == null) return;
                    try {
                      await ref.read(erpApiServiceProvider).bookOpdAppointment({
                        'branchId': ref.read(erpContextProvider).activeBranchId,
                        'patientId': patient.id,
                        'doctorStaffId': doctorStaffId,
                        'departmentId': _selectedDeptId,
                        'appointmentDate': dateCtrl.text.trim(),
                        'startTime': startCtrl.text.trim(),
                        'endTime': endCtrl.text.trim(),
                        'visitType': visitType,
                        'chiefComplaint': complaintCtrl.text.trim(),
                      });
                      if (ctx.mounted) Navigator.pop(ctx);
                      if (mounted) {
                        showErpSnack(context, 'OPD appointment booked & consultation charge posted.');
                        await _loadAll();
                      }
                    } catch (e) {
                      if (ctx.mounted) showErpSnack(ctx, '$e', isError: true);
                    }
                  },
                  child: const Text('Confirm OPD Booking'),
                ),
              ],
            ),
          ),
        ),
      ),
    );

    dateCtrl.dispose();
    startCtrl.dispose();
    endCtrl.dispose();
    complaintCtrl.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return DefaultTabController(
      length: 2,
      child: Scaffold(
        appBar: AppBar(
          title: const Text('OPD Live Queue & Visits'),
          actions: [
            IconButton(icon: const Icon(Icons.calendar_month), onPressed: _openBookAppointmentModal),
            IconButton(icon: const Icon(Icons.refresh), onPressed: _loadAll),
          ],
          bottom: TabBar(
            tabs: [
              Tab(text: 'Live Queue (${_queue.length})'),
              Tab(text: 'Appointments (${_appointments.length})'),
            ],
          ),
        ),
        floatingActionButton: FloatingActionButton.extended(
          onPressed: _openCheckInModal,
          icon: const Icon(Icons.confirmation_number_outlined),
          label: const Text('Check-In Token'),
        ),
        body: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(
            children: [
              ErpBranchSwitcherBar(onBranchChanged: _loadAll),
              const SizedBox(height: 8),
              if (_departments.isNotEmpty)
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<String>(
                        value: _selectedDeptId,
                        decoration: const InputDecoration(labelText: 'Department', isDense: true),
                        items: _departments
                            .map((d) => DropdownMenuItem(
                                  value: d['id'].toString(),
                                  child: Text('${d['code']} — ${d['name']}'),
                                ))
                            .toList(),
                        onChanged: (v) {
                          setState(() => _selectedDeptId = v);
                          _loadAll();
                        },
                      ),
                    ),
                    const SizedBox(width: 8),
                    SizedBox(
                      width: 110,
                      child: TextFormField(
                        initialValue: _roomLabel,
                        decoration: const InputDecoration(labelText: 'Call Room', isDense: true),
                        onChanged: (v) => _roomLabel = v,
                      ),
                    ),
                  ],
                ),
              const SizedBox(height: 10),
              Expanded(
                child: _loading
                    ? const Center(child: CircularProgressIndicator())
                    : TabBarView(
                        children: [
                          // Queue Tab
                          _queue.isEmpty
                              ? const ErpEmptyState(
                                  icon: Icons.confirmation_number_outlined,
                                  message: 'No queue tokens today. Tap "Check-In Token" to issue one.',
                                )
                              : RefreshIndicator(
                                  onRefresh: _loadAll,
                                  child: ListView.separated(
                                    itemCount: _queue.length,
                                    separatorBuilder: (_, __) => const SizedBox(height: 8),
                                    itemBuilder: (_, i) {
                                      final t = _queue[i];
                                      final st = (t['status'] ?? '').toString();
                                      return Card(
                                        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                                        child: Padding(
                                          padding: const EdgeInsets.all(14),
                                          child: Column(
                                            crossAxisAlignment: CrossAxisAlignment.start,
                                            children: [
                                              Row(
                                                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                                children: [
                                                  Text(
                                                    '${t['tokenNumber']} · P${t['priority']}',
                                                    style: const TextStyle(
                                                      fontSize: 17,
                                                      fontWeight: FontWeight.w900,
                                                      color: AppColors.primary,
                                                    ),
                                                  ),
                                                  ErpStatusChip(status: st),
                                                ],
                                              ),
                                              const SizedBox(height: 4),
                                              Text(
                                                'Room: ${t['roomLabel'] ?? 'Waiting area'}',
                                                style: const TextStyle(fontSize: 12, color: AppColors.textSecondary),
                                              ),
                                              if (st != 'COMPLETED') ...[
                                                const SizedBox(height: 10),
                                                Wrap(
                                                  spacing: 8,
                                                  children: [
                                                    FilledButton(
                                                      onPressed: () async {
                                                        await ref.read(erpApiServiceProvider).callOpdQueueToken(
                                                              t['id'].toString(),
                                                              roomLabel: _roomLabel,
                                                            );
                                                        await _refreshBoardOnly();
                                                      },
                                                      child: const Text('Call Now'),
                                                    ),
                                                    OutlinedButton(
                                                      onPressed: () async {
                                                        await ref
                                                            .read(erpApiServiceProvider)
                                                            .updateOpdQueueTokenStatus(t['id'].toString(), 'TRIAGED');
                                                        await _refreshBoardOnly();
                                                      },
                                                      child: const Text('Triaged'),
                                                    ),
                                                    OutlinedButton(
                                                      onPressed: () async {
                                                        await ref
                                                            .read(erpApiServiceProvider)
                                                            .updateOpdQueueTokenStatus(t['id'].toString(), 'COMPLETED');
                                                        await _refreshBoardOnly();
                                                      },
                                                      child: const Text('Complete'),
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
                          // Appointments Tab
                          _appointments.isEmpty
                              ? const ErpEmptyState(
                                  icon: Icons.event_available_outlined,
                                  message: 'No OPD appointments booked yet.',
                                )
                              : ListView.separated(
                                  itemCount: _appointments.length,
                                  separatorBuilder: (_, __) => const SizedBox(height: 8),
                                  itemBuilder: (_, i) {
                                    final a = _appointments[i];
                                    final st = (a['status'] ?? '').toString();
                                    return Card(
                                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                                      child: ListTile(
                                        title: Text(
                                          '${a['appointmentDate']} · ${a['startTime'].toString().substring(0, 5)}',
                                          style: const TextStyle(fontWeight: FontWeight.w800),
                                        ),
                                        subtitle: Text('${a['visitType']} — ${a['chiefComplaint'] ?? 'Consultation'}'),
                                        trailing: Row(
                                          mainAxisSize: MainAxisSize.min,
                                          children: [
                                            ErpStatusChip(status: st),
                                            if (st == 'SCHEDULED')
                                              IconButton(
                                                icon: const Icon(Icons.login, color: AppColors.primary),
                                                tooltip: 'Check-In',
                                                onPressed: () async {
                                                  await ref.read(erpApiServiceProvider).checkInOpdQueue({
                                                    'departmentId': a['departmentId'],
                                                    'doctorStaffId': a['doctorStaffId'],
                                                    'patientId': a['patientId'],
                                                    'appointmentId': a['id'],
                                                    'priority': 3,
                                                  });
                                                  if (context.mounted) {
                                                    showErpSnack(context, 'Checked in patient.');
                                                    await _loadAll();
                                                  }
                                                },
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
            ],
          ),
        ),
      ),
    );
  }
}
