import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { useEffect, type ReactNode } from 'react';
import {
  getGetConversationsQueryKey,
  getGetThreadQueryKey,
  getGetUnreadCountQueryKey,
} from '@/api/generated/endpoints/chat/chat';
import type { ChatMessageResponse, ThreadResponse } from '@/api/generated/model';
import { currentUserQuery, endSuspendedSession, useCurrentUser } from './auth';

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

// One SignalR connection per signed-in browser tab. It only receives: the server pushes events and
// we fold them into the TanStack Query cache, so every component showing chat data updates by itself.
// Everything the user does (send, mark as read, ...) goes through the REST API.
export function ChatProvider({ children }: { children: ReactNode }) {
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  useEffect(() => {
    if (!user) return;

    // Same origin as the page, so the session cookie authenticates the connection.
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/chat')
      .withAutomaticReconnect()
      // Failed connections are expected (signed out, suspended, API restarting) and handled below with
      // retries and a "who am I" check; in production the library's own error logs are only noise.
      .configureLogging(import.meta.env.PROD ? LogLevel.None : LogLevel.Warning)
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
      void endSuspendedSession(queryClient);
      void navigate({ to: '/suspended' });
    });

    // After a reconnect we may have missed events; refetch what is on screen.
    const refetchChats = () =>
      void queryClient.invalidateQueries({
        predicate: (q) => String(q.queryKey[0]).startsWith('/api/chat'),
      });
    hub.onreconnected(refetchChats);

    // Connects, and keeps trying every 15 seconds while the server is away. The REST endpoints
    // work meanwhile; only the live updates wait. Once connected, chat data is loaded again: a message
    // sent between loading the page and opening the connection would otherwise stay invisible.
    let disposed = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const connect = (delay: number) => {
      clearTimeout(timer);
      timer = setTimeout(() => {
        if (disposed) return;
        hub
          .start()
          .then(refetchChats)
          .catch(() => connect(15_000));
      }, delay);
    };

    // The server closes the connection when the session ends (logout everywhere, password change,
    // ban, new role): asking who we are again shows the signed-out state at once (and this effect
    // ends). Automatic reconnect also gives up after about 40 seconds (an API restart): start over.
    hub.onclose(() => {
      void queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
      if (!disposed) connect(5_000);
    });

    // Start one tick later: React's development StrictMode mounts, unmounts and remounts every
    // component once, and this way the throw-away first mount never opens a connection.
    connect(0);

    return () => {
      disposed = true;
      clearTimeout(timer);
      if (hub.state !== HubConnectionState.Disconnected) void hub.stop();
    };
  }, [user?.id, queryClient, navigate]); // eslint-disable-line react-hooks/exhaustive-deps

  return children;
}
