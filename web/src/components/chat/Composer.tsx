import { useQueryClient } from '@tanstack/react-query';
import { useState, type FormEvent, type KeyboardEvent } from 'react';
import { errorMessage } from '@/api/fetcher';
import { useSendMessage } from '@/api/generated/endpoints/chat/chat';
import { Button, ErrorBox, Textarea } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { addMessageToThread } from '@/lib/chat';

const maxLength = 1000;

// Message box. Enter sends, Shift+Enter starts a new line.
export function Composer({ adId, partner }: { adId: number; partner: string }) {
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const send = useSendMessage();
  const [body, setBody] = useState('');

  async function submit(e?: FormEvent) {
    e?.preventDefault();
    const text = body.trim();
    if (!text || send.isPending) return;

    const message = await send
      .mutateAsync({ adId, partnerUserName: partner, data: { body: text } })
      .catch(() => null); // the error is shown below the box
    if (!message) return;

    setBody('');
    // The hub usually delivers the message first; this covers the case where real-time is down.
    if (user) addMessageToThread(queryClient, message, user.userName);
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      void submit();
    }
  }

  return (
    <form onSubmit={submit} className="space-y-2">
      {send.error && <ErrorBox>{errorMessage(send.error)}</ErrorBox>}
      <div className="flex items-end gap-2">
        <Textarea
          value={body}
          onChange={(e) => setBody(e.target.value)}
          onKeyDown={onKeyDown}
          maxLength={maxLength}
          placeholder="Write a message… (Enter to send, Shift+Enter for a new line)"
          className="min-h-12 flex-1 resize-none"
          rows={2}
        />
        <Button type="submit" loading={send.isPending} disabled={!body.trim()}>
          Send
        </Button>
      </div>
    </form>
  );
}
