import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr';
import { useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import {
  getGetConversationsQueryKey,
  getGetThreadQueryKey,
  getGetUnreadCountQueryKey,
} from '@/api/generated/endpoints/chat/chat';
import type { ChatMessageResponse, ThreadResponse } from '@/api/generated/model';
import { currentUserQuery, useCurrentUser } from './auth';

// Hub-only payload (SignalR events are not part of the OpenAPI document).
type MessagesReadEvent = { adId: number; readerUserName: string; readAtUtc: string };

// Appends a message to the cached thread it belongs to (if that thread is loaded), once.
// Used for messages pushed by the hub and for the answer to our own send request,
// whichever arrives first.
export function addMessageToThread(
  queryClient: QueryClient,
  message: ChatMessageResponse,
  myUserName: string,
) {
  const partner =
    message.senderUserName === myUserName ? message.receiverUserName : message.senderUserName;

  queryClient.setQueryData<ThreadResponse>(getGetThreadQueryKey(message.adId, partner), (thread) =>
    thread && !thread.messages.some((m) => m.id === message.id)
      ? { ...thread, messages: [...thread.messages, message] }
      : thread,
  );
}

const ChatContext = createContext<HubConnection | null>(null);
export const useChatConnection = () => useContext(ChatContext);

// One SignalR connection per signed-in browser tab. The server pushes events, and we fold them
// into the TanStack Query cache, so every component showing chat data updates by itself.
export function ChatProvider({ children }: { children: ReactNode }) {
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [connection, setConnection] = useState<HubConnection | null>(null);

  useEffect(() => {
    if (!user) return;

    // Same origin as the page, so the session cookie authenticates the connection.
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/chat')
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    hub.on('MessageReceived', (message: ChatMessageResponse) => {
      addMessageToThread(queryClient, message, user.userName);
      void queryClient.invalidateQueries({ queryKey: getGetConversationsQueryKey() });
      void queryClient.invalidateQueries({ queryKey: getGetUnreadCountQueryKey() });
    });

    hub.on('MessagesRead', (e: MessagesReadEvent) => {
      // My messages were read by the partner: refresh any open thread about that ad.
      void queryClient.invalidateQueries({
        predicate: (q) => String(q.queryKey[0]).startsWith(`/api/chat/threads/${e.adId}/`),
      });
      void queryClient.invalidateQueries({ queryKey: getGetConversationsQueryKey() });
      void queryClient.invalidateQueries({ queryKey: getGetUnreadCountQueryKey() });
    });

    hub.on('AccountSuspended', () => {
      void hub.stop();
      queryClient.setQueryData(currentUserQuery.queryKey, null);
      void navigate({ to: '/suspended' });
    });

    // After a reconnect we may have missed events; refetch what is on screen.
    hub.onreconnected(
      () =>
        void queryClient.invalidateQueries({
          predicate: (q) => String(q.queryKey[0]).startsWith('/api/chat'),
        }),
    );

    // Start one tick later: React's development StrictMode mounts, unmounts and remounts every
    // component once, and this way the throw-away first mount never opens a connection.
    const timer = setTimeout(() => {
      hub
        .start()
        .then(() => setConnection(hub))
        .catch(() => {
          /* the REST endpoints still work without real-time updates */
        });
    }, 0);

    return () => {
      clearTimeout(timer);
      setConnection(null);
      if (hub.state !== HubConnectionState.Disconnected) void hub.stop();
    };
  }, [user?.id, queryClient, navigate]); // eslint-disable-line react-hooks/exhaustive-deps

  return <ChatContext.Provider value={connection}>{children}</ChatContext.Provider>;
}
