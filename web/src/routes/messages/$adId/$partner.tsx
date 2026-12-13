import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type FormEvent,
  type KeyboardEvent,
} from 'react';
import { ApiError, errorMessage } from '@/api/fetcher';
import {
  getGetThreadQueryKey,
  getGetUnreadCountQueryKey,
  getThread,
  useBlockUser,
  useReportThread,
  useSendMessage,
  useSharePhone,
  useUnblockUser,
  useGetThread,
} from '@/api/generated/endpoints/chat/chat';
import { ReportReason, type ChatMessageResponse, type ThreadResponse } from '@/api/generated/model';
import {
  Avatar,
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Modal,
  Notice,
  PageSpinner,
  Select,
  Textarea,
  cn,
} from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { useChatConnection } from '@/lib/chat';
import { formatPrice, formatTime } from '@/lib/format';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/messages/$adId/$partner')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Thread,
});

function Thread() {
  const { adId: adIdParam, partner } = Route.useParams();
  const adId = Number(adIdParam);
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const connection = useChatConnection();
  const thread = useGetThread(adId, partner);
  const [older, setOlder] = useState<ChatMessageResponse[]>([]);
  const [hasOlder, setHasOlder] = useState<boolean | null>(null);
  const [reportOpen, setReportOpen] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const bottomRef = useRef<HTMLDivElement>(null);

  const messages = [...older, ...(thread.data?.messages ?? [])];
  const lastId = thread.data?.messages.at(-1)?.id;

  // Opening the thread marked messages as read on the server; refresh the badge.
  useEffect(() => {
    void queryClient.invalidateQueries({ queryKey: getGetUnreadCountQueryKey() });
  }, [thread.dataUpdatedAt, queryClient]);

  // A new message arrived while this thread is open: it is read now.
  useEffect(() => {
    const last = thread.data?.messages.at(-1);
    if (connection && last && last.senderUserName === partner && !last.readAtUtc) {
      void connection.invoke('MarkThreadRead', adId, partner).catch(() => undefined);
    }
  }, [lastId]); // eslint-disable-line react-hooks/exhaustive-deps

  useLayoutEffect(() => bottomRef.current?.scrollIntoView({ block: 'end' }), [lastId]);

  async function loadOlder() {
    const first = messages[0];
    if (!first) return;
    const page = await getThread(adId, partner, { beforeId: first.id });
    setOlder((o) => [...page.messages, ...o]);
    setHasOlder(page.hasOlder);
  }

  if (thread.isPending) return <PageSpinner />;
  if (!thread.data) {
    return (
      <EmptyState title="This conversation is not available">
        {thread.error instanceof ApiError && thread.error.status === 403
          ? 'Chats are only possible between the seller and a buyer.'
          : errorMessage(thread.error)}
      </EmptyState>
    );
  }

  const t = thread.data;
  const setThread = (patch: Partial<ThreadResponse>) =>
    queryClient.setQueryData<ThreadResponse>(getGetThreadQueryKey(adId, partner), (old) =>
      old ? { ...old, ...patch } : old,
    );

  return (
    <div className="mx-auto flex h-[calc(100vh-9rem)] max-w-3xl flex-col gap-3">
      <Card className="flex items-center gap-4 py-3">
        <Link
          to="/ads/$adId"
          params={{ adId: String(t.ad.id) }}
          className="flex min-w-0 flex-1 items-center gap-3"
        >
          {t.ad.imageUrl ? (
            <img src={t.ad.imageUrl} alt="" className="size-12 rounded-lg object-cover" />
          ) : (
            <div className="size-12 rounded-lg bg-slate-100" />
          )}
          <div className="min-w-0">
            <p className="truncate font-medium hover:underline">{t.ad.title}</p>
            <p className="text-sm text-brand-700">{formatPrice(t.ad.price)}</p>
          </div>
        </Link>
        <Link
          to="/users/$userName"
          params={{ userName: t.partner.userName }}
          className="flex items-center gap-2"
        >
          <Avatar url={t.partner.avatarUrl} name={t.partner.userName} size={32} />
          <span className="hidden text-sm font-medium sm:inline">{t.partner.userName}</span>
          {t.partner.isAdmin && <Badge className="bg-brand-100 text-brand-800">Admin</Badge>}
        </Link>
        <ThreadMenu
          thread={t}
          partner={partner}
          adId={adId}
          onChange={setThread}
          onReport={() => setReportOpen(true)}
          onNotice={setNotice}
        />
      </Card>

      {notice && <Notice>{notice}</Notice>}

      <Card className="flex-1 space-y-2 overflow-y-auto">
        {(hasOlder ?? t.hasOlder) && (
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
        {messages.map((m, i) => {
          const mine = m.senderUserName === user?.userName;
          const lastMine =
            mine && !messages.slice(i + 1).some((x) => x.senderUserName === user?.userName);
          return (
            <div key={m.id} className={cn('flex flex-col', mine ? 'items-end' : 'items-start')}>
              <div
                className={cn(
                  'max-w-[80%] rounded-2xl px-4 py-2 text-sm whitespace-pre-wrap break-words',
                  mine ? 'rounded-br-sm bg-brand-600 text-white' : 'rounded-bl-sm bg-slate-100',
                )}
              >
                {m.body}
              </div>
              <span className="mt-0.5 px-1 text-[11px] text-muted">
                {formatTime(m.sentAtUtc)}
                {lastMine && (m.readAtUtc ? ' · Seen' : ' · Sent')}
              </span>
            </div>
          );
        })}
        <div ref={bottomRef} />
      </Card>

      <Composer thread={t} adId={adId} partner={partner} />

      <ReportModal
        open={reportOpen}
        onClose={() => setReportOpen(false)}
        adId={adId}
        partner={partner}
        onDone={() => (
          setThread({ alreadyReported: true }),
          setNotice('Report sent. An administrator will review this chat.')
        )}
      />
    </div>
  );
}

function Composer({
  thread,
  adId,
  partner,
}: {
  thread: ThreadResponse;
  adId: number;
  partner: string;
}) {
  const [body, setBody] = useState('');
  const send = useSendMessage();
  const queryClient = useQueryClient();

  async function submit(e?: FormEvent) {
    e?.preventDefault();
    const text = body.trim();
    if (!text) return;
    try {
      const message = await send.mutateAsync({
        adId,
        partnerUserName: partner,
        data: { body: text },
      });
      setBody('');
      // The hub event usually arrives first; this covers the case where real-time is unavailable.
      queryClient.setQueryData<ThreadResponse>(getGetThreadQueryKey(adId, partner), (old) =>
        old && !old.messages.some((m) => m.id === message.id)
          ? { ...old, messages: [...old.messages, message] }
          : old,
      );
    } catch {
      /* shown below */
    }
  }

  const onKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      void submit();
    }
  };

  if (!thread.canSend) {
    return (
      <Notice>
        {thread.partner.isBanned
          ? 'This user is no longer available.'
          : thread.isBlockedByMe
            ? 'You blocked this user. Unblock them to send messages.'
            : 'You cannot reply to this conversation.'}
      </Notice>
    );
  }

  return (
    <form onSubmit={submit} className="space-y-2">
      {send.error && <ErrorBox>{errorMessage(send.error)}</ErrorBox>}
      <div className="flex items-end gap-2">
        <Textarea
          value={body}
          onChange={(e) => setBody(e.target.value)}
          onKeyDown={onKeyDown}
          maxLength={1000}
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

function ThreadMenu({
  thread,
  partner,
  adId,
  onChange,
  onReport,
  onNotice,
}: {
  thread: ThreadResponse;
  partner: string;
  adId: number;
  onChange: (patch: Partial<ThreadResponse>) => void;
  onReport: () => void;
  onNotice: (text: string) => void;
}) {
  const [open, setOpen] = useState(false);
  const block = useBlockUser();
  const unblock = useUnblockUser();
  const sharePhone = useSharePhone();
  const item = 'block w-full px-4 py-2 text-left text-sm hover:bg-slate-50 disabled:opacity-50';

  return (
    <div className="relative">
      <Button variant="ghost" size="sm" onClick={() => setOpen(!open)} aria-label="More actions">
        ⋯
      </Button>
      {open && (
        <div
          className="absolute right-0 z-10 mt-1 w-56 overflow-hidden rounded-xl bg-white py-1 shadow-lg ring-1 ring-slate-200"
          onClick={() => setOpen(false)}
        >
          <button
            className={item}
            disabled={!thread.canSharePhone}
            title={thread.canSharePhone ? undefined : 'Add a phone number in Settings first'}
            onClick={() =>
              sharePhone
                .mutateAsync({ adId, partnerUserName: partner })
                .catch((e) => onNotice(errorMessage(e)))
            }
          >
            📞 Share my phone number
          </button>
          {!thread.partner.isAdmin &&
            (thread.isBlockedByMe ? (
              <button
                className={item}
                onClick={async () => (
                  await unblock.mutateAsync({ userName: partner }),
                  onChange({ isBlockedByMe: false, canSend: !thread.hasBlockedMe })
                )}
              >
                Unblock {partner}
              </button>
            ) : (
              <button
                className={item}
                onClick={async () => (
                  await block.mutateAsync({ userName: partner }),
                  onChange({ isBlockedByMe: true, canSend: false })
                )}
              >
                🚫 Block {partner}
              </button>
            ))}
          {!thread.partner.isAdmin && (
            <button
              className={`${item} text-red-600`}
              disabled={thread.alreadyReported}
              onClick={onReport}
            >
              {thread.alreadyReported ? 'Reported' : '⚠️ Report this chat'}
            </button>
          )}
        </div>
      )}
    </div>
  );
}

const reasonLabels: Record<ReportReason, string> = {
  Spam: 'Spam',
  Harassment: 'Harassment',
  Scam: 'Scam or fraud',
  InappropriateContent: 'Inappropriate content',
  Other: 'Other',
};

function ReportModal({
  open,
  onClose,
  adId,
  partner,
  onDone,
}: {
  open: boolean;
  onClose: () => void;
  adId: number;
  partner: string;
  onDone: () => void;
}) {
  const report = useReportThread();
  const [reason, setReason] = useState<ReportReason>('Scam');
  const [description, setDescription] = useState('');

  async function submit(e: FormEvent) {
    e.preventDefault();
    await report.mutateAsync({ adId, partnerUserName: partner, data: { reason, description } });
    setDescription('');
    onClose();
    onDone();
  }

  return (
    <Modal open={open} onClose={onClose} title={`Report your chat with ${partner}`}>
      <form onSubmit={submit} className="space-y-4">
        <Field label="Reason">
          <Select value={reason} onChange={(e) => setReason(e.target.value as ReportReason)}>
            {Object.values(ReportReason).map((r) => (
              <option key={r} value={r}>
                {reasonLabels[r]}
              </option>
            ))}
          </Select>
        </Field>
        <Field label="What happened?" hint={`${description.length}/500 (at least 20 characters)`}>
          <Textarea
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            maxLength={500}
          />
        </Field>
        <p className="text-xs text-muted">
          An administrator will be able to read this conversation to review your report.
        </p>
        {report.error && <ErrorBox>{errorMessage(report.error)}</ErrorBox>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="danger"
            loading={report.isPending}
            disabled={description.trim().length < 20}
          >
            Send report
          </Button>
        </div>
      </form>
    </Modal>
  );
}
