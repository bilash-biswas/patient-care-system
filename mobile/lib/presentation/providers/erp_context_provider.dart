import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:patient_management_app/data/datasources/local/shared_prefs.dart';
import 'package:patient_management_app/data/datasources/remote/erp_api_service.dart';
import 'package:patient_management_app/injection_container.dart';
import 'package:patient_management_app/presentation/providers/auth_provider.dart';

class ErpBranchItem {
  final String id;
  final String code;
  final String name;
  final bool isActive;

  const ErpBranchItem({
    required this.id,
    required this.code,
    required this.name,
    this.isActive = true,
  });

  factory ErpBranchItem.fromJson(Map<String, dynamic> json) {
    return ErpBranchItem(
      id: (json['id'] ?? '').toString(),
      code: (json['code'] ?? '').toString(),
      name: (json['name'] ?? '').toString(),
      isActive: json['isActive'] != false,
    );
  }
}

class ErpContextState {
  final List<ErpBranchItem> branches;
  final String? activeBranchId;
  final List<String> permissions;
  final bool isLoading;
  final bool isLoaded;
  final String? error;

  const ErpContextState({
    this.branches = const [],
    this.activeBranchId,
    this.permissions = const [],
    this.isLoading = false,
    this.isLoaded = false,
    this.error,
  });

  ErpBranchItem? get activeBranch {
    if (branches.isEmpty) return null;
    if (activeBranchId == null) return branches.first;
    for (final b in branches) {
      if (b.id == activeBranchId) return b;
    }
    return branches.first;
  }

  bool hasPermission(String? requiredPermission, {String? userRole}) {
    if (requiredPermission == null || requiredPermission.isEmpty) return true;
    if (userRole == 'Admin' || userRole == 'SuperAdmin') return true;
    if (permissions.contains('*') || permissions.contains(requiredPermission)) {
      return true;
    }
    return false;
  }

  ErpContextState copyWith({
    List<ErpBranchItem>? branches,
    String? activeBranchId,
    List<String>? permissions,
    bool? isLoading,
    bool? isLoaded,
    String? error,
  }) {
    return ErpContextState(
      branches: branches ?? this.branches,
      activeBranchId: activeBranchId ?? this.activeBranchId,
      permissions: permissions ?? this.permissions,
      isLoading: isLoading ?? this.isLoading,
      isLoaded: isLoaded ?? this.isLoaded,
      error: error,
    );
  }
}

class ErpContextNotifier extends StateNotifier<ErpContextState> {
  final ErpApiService _erpApi;
  final SharedPrefs _prefs;

  ErpContextNotifier(this._erpApi, this._prefs) : super(const ErpContextState());

  Future<void> loadContext({bool force = false}) async {
    if (state.isLoading || (state.isLoaded && !force)) return;
    state = state.copyWith(isLoading: true, error: null);
    try {
      final savedBranchId = await _prefs.getString('activeBranchId');
      final permFuture = _erpApi.getMyPermissions().catchError((_) => <String, dynamic>{});
      final branchFuture = _erpApi.getBranches().catchError((_) => <Map<String, dynamic>>[]);

      final permData = await permFuture;
      final branchRaw = await branchFuture;

      final perms = (permData['permissions'] is List)
          ? (permData['permissions'] as List).map((e) => e.toString()).toList()
          : <String>[];

      final branches = branchRaw.map(ErpBranchItem.fromJson).toList();

      String? resolvedBranchId = savedBranchId;
      if (resolvedBranchId == null || !branches.any((b) => b.id == resolvedBranchId)) {
        final fromPerms = permData['activeBranchId']?.toString();
        if (fromPerms != null && fromPerms.isNotEmpty) {
          resolvedBranchId = fromPerms;
        } else if (branches.isNotEmpty) {
          resolvedBranchId = branches.first.id;
        }
      }

      if (resolvedBranchId != null && resolvedBranchId.isNotEmpty) {
        await _prefs.setString('activeBranchId', resolvedBranchId);
      }

      state = state.copyWith(
        branches: branches,
        activeBranchId: resolvedBranchId,
        permissions: perms,
        isLoading: false,
        isLoaded: true,
      );
    } catch (e) {
      state = state.copyWith(
        isLoading: false,
        isLoaded: true,
        error: e.toString(),
      );
    }
  }

  Future<void> selectBranch(String branchId) async {
    await _prefs.setString('activeBranchId', branchId);
    state = state.copyWith(activeBranchId: branchId);
  }

  void reset() {
    state = const ErpContextState();
  }
}

final erpApiServiceProvider = Provider<ErpApiService>((ref) => sl<ErpApiService>());

final erpContextProvider = StateNotifierProvider<ErpContextNotifier, ErpContextState>((ref) {
  final isAuthenticated = ref.watch(isAuthenticatedProvider);
  final notifier = ErpContextNotifier(sl<ErpApiService>(), sl<SharedPrefs>());
  if (isAuthenticated) {
    notifier.loadContext();
  } else {
    notifier.reset();
  }
  return notifier;
});
