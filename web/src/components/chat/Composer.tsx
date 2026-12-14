import { useQueryClient } from '@tanstack/react-query';
import { limits } from '@/lib/limits';
import { useState, type FormEvent, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage } from '@/api/fetcher';
import { getGetThreadQueryKey, useSendMessage } from '@/api/generated/endpoints/chat/chat';
import { Button, ErrorBox, Textarea } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { addMessageToThread } from '@/lib/chat';

// Message box. With a keyboard Enter sends and Shift+Enter starts a new line; on touch screens
// Enter is a new line and the Send button sends (there is no Shift key to press).
const touchScreen = () => window.matchMedia('(pointer: coarse)').matches;
export function Composer({ adId, partner }: { adId: number; partner: string }) {
  const { t } = useTranslation();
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
      .catch((error: unknown) => {
        // Sending is no longer allowed (blocked in the meantime, ad deleted): reload the chat, so
        // the reason replaces this box instead of every new try failing the same way.
        if (error instanceof ApiError && (error.status === 403 || error.status === 404))
          void queryClient.invalidateQueries({ queryKey: getGetThreadQueryKey(adId, partner) });
        return null; // the error is shown below the box
      });
    if (!message) return;

    // Only clear what was sent: text typed while sending stays.
    setBody((current) => (current.trim() === text ? '' : current));
    // The hub usually delivers the message first; this covers the case where real-time is down.
    if (user) addMessageToThread(queryClient, message, user.userName);
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing && !touchScreen()) {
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
          aria-label={t('chat.messageLabel')}
          maxLength={limits.chatMessage}
          placeholder={t(touchScreen() ? 'chat.placeholder' : 'chat.placeholderDesktop')}
          className="min-h-12 flex-1 resize-none"
          rows={2}
        />
        <Button type="submit" loading={send.isPending} disabled={!body.trim()}>
          {t('chat.send')}
        </Button>
      </div>
    </form>
  );
}
