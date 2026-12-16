import * as signalR from '@microsoft/signalr';
import { getDesktopBridge, getRuntimeApiOrigin } from '@/core/desktop';
import { store } from '@/presentation/store';
import { addMessage, addNotification, setOnlineStatus } from '@/presentation/store/slices/chatSlice';

class SignalRService {
  private notificationConnection: signalR.HubConnection | null = null;
  private chatConnection: signalR.HubConnection | null = null;
  private queueConnection: signalR.HubConnection | null = null;

  private getHubOrigin(): string {
    if (process.env.NEXT_PUBLIC_HUB_URL) {
      return process.env.NEXT_PUBLIC_HUB_URL.replace(/\/api\/?$/i, '');
    }
    return getRuntimeApiOrigin();
  }

  async startConnections(token: string) {
    const hubOrigin = this.getHubOrigin();
    this.notificationConnection = new signalR.HubConnectionBuilder()
      .withUrl(`${hubOrigin}/hubs/notifications`, {
        accessTokenFactory: () => token
      })
      .withAutomaticReconnect()
      .build();

    this.chatConnection = new signalR.HubConnectionBuilder()
      .withUrl(`${hubOrigin}/hubs/chat`, {
        accessTokenFactory: () => token
      })
      .withAutomaticReconnect()
      .build();

    this.notificationConnection.on('ReceiveNotification', (message: string) => {
      store.dispatch(addNotification(message));
      void getDesktopBridge()?.notifications.show('PatientCare Hospital ERP', message);
    });

    this.notificationConnection.on('ReceiveBroadcast', (message: string) => {
      store.dispatch(addNotification(message));
      void getDesktopBridge()?.notifications.show('Hospital Clinical Broadcast', message);
    });

    this.chatConnection.on('ReceiveMessage', (message: any) => {
      store.dispatch(addMessage(message));
    });

    try {
      await Promise.all([
        this.notificationConnection.start(),
        this.chatConnection.start()
      ]);
      store.dispatch(setOnlineStatus(true));
      console.log('SignalR Connections Started');
    } catch (err) {
      console.error('SignalR Connection Error: ', err);
      store.dispatch(setOnlineStatus(false));
    }
  }

  async sendMessage(receiverId: string, content: string) {
    if (this.chatConnection?.state === signalR.HubConnectionState.Connected) {
      await this.chatConnection.invoke('SendMessage', receiverId, content);
    } else {
      console.error('Chat connection not active');
    }
  }

  async subscribeOpdQueueBoard(
    token: string,
    branchId: string,
    departmentId: string,
    onQueueUpdated: (tokenPayload: Record<string, unknown>) => void,
    onTokenCalled?: (tokenPayload: Record<string, unknown>) => void
  ) {
    if (this.queueConnection) {
      await this.queueConnection.stop();
    }

    const hubOrigin = this.getHubOrigin();
    this.queueConnection = new signalR.HubConnectionBuilder()
      .withUrl(`${hubOrigin}/hubs/queue`, {
        accessTokenFactory: () => token
      })
      .withAutomaticReconnect()
      .build();

    this.queueConnection.on('QueueUpdated', onQueueUpdated);
    if (onTokenCalled) {
      this.queueConnection.on('TokenCalled', onTokenCalled);
    }

    await this.queueConnection.start();
    await this.queueConnection.invoke('JoinDepartmentBoard', branchId, departmentId);
  }

  stopConnections() {
    this.notificationConnection?.stop();
    this.chatConnection?.stop();
    this.queueConnection?.stop();
    store.dispatch(setOnlineStatus(false));
  }
}

export const signalRService = new SignalRService();
