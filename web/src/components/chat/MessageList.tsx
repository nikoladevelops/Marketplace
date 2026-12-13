import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { getThread } from '@/api/generated/endpoints/chat/chat';
import type { ChatMessageResponse, ThreadResponse } from '@/api/generated/model';
import { Button, Card, cn } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { useChatConnection } from '@/lib/chat';
import { formatTime } from '@/lib/format';

type OlderMessages = { messages: ChatMessageResponse[]; hasOlder: boolean };

// The conversation: newest message at the bottom, "Load older messages" at the top.
export function MessageList({
  adId,
  partner,
  thread,
}: {
  adId: number;
  partner: string;
  thread: ThreadResponse;
}) {
  const { user } = useCurrentUser();
  const connection = useChatConnection();
  const [older, setOlder] = useState<OlderMessages | null>(null);
  const bottomRef = useRef<HTMLDivElement>(null);

  const messages = [...(older?.messages ?? []), ...thread.messages];
  const hasOlder = older ? older.hasOlder : thread.hasOlder;
  const newest = thread.messages.at(-1);
  const myLastMessageId = messages.findLast((m) => m.senderUserName === user?.userName)?.id;

  // A message from the partner arrived while this chat is open: it counts as read.
  useEffect(() => {
    if (connection && newest && newest.senderUserName === partner && !newest.readAtUtc) {
      void connection.invoke('MarkThreadRead', adId, partner).catch(() => undefined);
    }
  }, [newest?.id]); // eslint-disable-line react-hooks/exhaustive-deps

  useLayoutEffect(() => bottomRef.current?.scrollIntoView({ block: 'end' }), [newest?.id]);

  async function loadOlder() {
    const oldest = messages[0];
    if (!oldest) return;
    const page = await getThread(adId, partner, { beforeId: oldest.id });
    setOlder({ messages: [...page.messages, ...(older?.messages ?? [])], hasOlder: page.hasOlder });
  }

  return (
    <Card className="flex-1 space-y-2 overflow-y-auto">
      {hasOlder && (
        <div className="text-center">
          <Button variant="ghost" size="sm" onClick={loadOlder}>
            Load older messages
          </Button>
        </div>
      )}

      {messages.length === 0 && (
        <p className="py-10 text-center text-sm text-muted">
          Say hello! Ask about the condition, price or pick-up.
        </p>
      )}

      {messages.map((m) => (
        <MessageBubble
          key={m.id}
          message={m}
          mine={m.senderUserName === user?.userName}
          showStatus={m.id === myLastMessageId}
        />
      ))}

      <div ref={bottomRef} />
    </Card>
  );
}

function MessageBubble({
  message,
  mine,
  showStatus,
}: {
  message: ChatMessageResponse;
  mine: boolean;
  showStatus: boolean;
}) {
  return (
    <div className={cn('flex flex-col', mine ? 'items-end' : 'items-start')}>
      {/* React escapes the text: a message containing HTML is shown as text, never run. */}
      <div
        className={cn(
          'max-w-[80%] rounded-2xl px-4 py-2 text-sm whitespace-pre-wrap break-words',
          mine ? 'rounded-br-sm bg-brand-600 text-white' : 'rounded-bl-sm bg-slate-100',
        )}
      >
        {message.body}
      </div>
      <span className="mt-0.5 px-1 text-[11px] text-muted">
        {formatTime(message.sentAtUtc)}
        {showStatus && (message.readAtUtc ? ' · Seen' : ' · Sent')}
      </span>
    </div>
  );
}
