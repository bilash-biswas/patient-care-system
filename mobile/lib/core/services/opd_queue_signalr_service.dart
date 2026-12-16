import 'package:flutter/foundation.dart';
import 'package:signalr_core/signalr_core.dart';
import 'package:patient_management_app/core/constants/api_constants.dart';

class OpdQueueSignalRService {
  HubConnection? _connection;
  bool _isConnecting = false;

  Future<void> subscribeDepartmentBoard({
    required String token,
    required String branchId,
    required String departmentId,
    required VoidCallback onQueueUpdated,
    void Function(String tokenNumber, String roomLabel)? onTokenCalled,
  }) async {
    if (_isConnecting) return;
    _isConnecting = true;
    try {
      await disconnect();
      final hubUrl = '${ApiConstants.hubOrigin}/hubs/queue';

      _connection = HubConnectionBuilder()
          .withUrl(
            hubUrl,
            HttpConnectionOptions(accessTokenFactory: () async => token),
          )
          .withAutomaticReconnect()
          .build();

      _connection!.on('QueueUpdated', (_) => onQueueUpdated());
      _connection!.on('TokenCalled', (args) {
        if (args != null && args.isNotEmpty && args[0] is Map) {
          final payload = Map<String, dynamic>.from(args[0] as Map);
          final tok = (payload['tokenNumber'] ?? '').toString();
          final room = (payload['roomLabel'] ?? 'Consultation Room').toString();
          onTokenCalled?.call(tok, room);
        }
        onQueueUpdated();
      });

      await _connection!.start();
      await _connection!.invoke(
        'JoinDepartmentBoard',
        args: [branchId, departmentId],
      );
    } catch (e) {
      if (kDebugMode) debugPrint('SignalR OPD Queue Error: $e');
    } finally {
      _isConnecting = false;
    }
  }

  Future<void> disconnect() async {
    if (_connection != null) {
      try {
        await _connection!.stop();
      } catch (_) {}
      _connection = null;
    }
  }
}
