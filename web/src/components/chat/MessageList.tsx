import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getThread, markThreadRead } from '@/api/generated/endpoints/chat/chat';
import type { ChatMessageResponse, ThreadResponse } from '@/api/generated/model';
import { Button, Card, cn } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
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
  const { t } = useTranslation();
  const { user } = useCurrentUser();
  const [older, setOlder] = useState<OlderMessages | null>(null);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const bottomRef = useRef<HTMLDivElement>(null);

  // Every message shown so far, by id. The thread query holds only the newest 50, and a refetch (the
  // partner read our messages, a reconnect) moves that window: messages that slid out of it vanished
  // from between the older pages and the newest ones. The newest copy of a message wins (read receipts).
  const seen = useRef(new Map<number, ChatMessageResponse>()).current;
  for (const m of [...(older?.messages ?? []), ...thread.messages]) seen.set(m.id, m);
  const messages = [...seen.values()].sort((a, b) => a.id - b.id);
  const hasOlder = older ? older.hasOlder : thread.hasOlder;
  const newest = thread.messages.at(-1);
  const myLastMessageId = messages.findLast((m) => m.senderUserName === user?.userName)?.id;

  // A message from the partner arrived while this chat is open: it counts as read.
  useEffect(() => {
    if (newest && newest.senderUserName === partner && !newest.readAtUtc) {
      void markThreadRead(adId, partner).catch(() => undefined);
    }
  }, [newest?.id]); // eslint-disable-line react-hooks/exhaustive-deps

  // Block body on purpose: newer browsers return a Promise from scrollIntoView, and React would try
  // to call whatever an effect returns as its clean-up function.
  useLayoutEffect(() => {
    bottomRef.current?.scrollIntoView({ block: 'end' });
  }, [newest?.id]);

  // One page at a time: a double click would otherwise load the same page twice.
  async function loadOlder() {
    const oldest = messages[0];
    if (!oldest || loadingOlder) return;
    setLoadingOlder(true);
    try {
      const page = await getThread(adId, partner, { beforeId: oldest.id });
      setOlder({
        messages: [...page.messages, ...(older?.messages ?? [])],
        hasOlder: page.hasOlder,
      });
    } catch {
      // Offline or the chat is gone: the button stays, so the user can try again.
    } finally {
      setLoadingOlder(false);
    }
  }

  return (
    <Card className="flex-1 space-y-2 overflow-y-auto px-3 sm:px-5">
      {hasOlder && (
        <div className="text-center">
          <Button variant="ghost" size="sm" onClick={loadOlder} loading={loadingOlder}>
            {t('chat.loadOlder')}
          </Button>
        </div>
      )}

      {messages.length === 0 && (
        <p className="py-10 text-center text-sm text-muted">{t('chat.sayHello')}</p>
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
  const { t } = useTranslation();
  return (
    <div className={cn('flex flex-col', mine ? 'items-end' : 'items-start')}>
      {/* React escapes the text: a message containing HTML is shown as text, never run. */}
      <div
        className={cn(
          'max-w-[85%] rounded-2xl px-4 py-2 text-[15px] whitespace-pre-wrap break-words sm:max-w-[75%] sm:text-sm',
          mine ? 'rounded-br-sm bg-brand-600 text-white' : 'rounded-bl-sm bg-fill',
        )}
      >
        {message.body}
      </div>
      <span className="mt-0.5 px-1 text-xs text-muted">
        {formatTime(message.sentAtUtc)}
        {showStatus && ` · ${message.readAtUtc ? t('chat.seen') : t('chat.sent')}`}
      </span>
    </div>
  );
}
