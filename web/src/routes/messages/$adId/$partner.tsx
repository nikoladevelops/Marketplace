import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { ApiError, errorMessage } from '@/api/fetcher';
import { getGetUnreadCountQueryKey, useGetThread } from '@/api/generated/endpoints/chat/chat';
import type { ThreadResponse } from '@/api/generated/model';
import { Composer } from '@/components/chat/Composer';
import { MessageList } from '@/components/chat/MessageList';
import { ThreadActions } from '@/components/chat/ThreadActions';
import { Avatar, Badge, Card, EmptyState, Notice, PageSpinner } from '@/components/ui';
import { formatPrice } from '@/lib/format';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/messages/$adId/$partner')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: ChatPage,
});

// One conversation about one ad. New messages arrive over SignalR (see lib/chat.tsx).
function ChatPage() {
  const { adId: adIdParam, partner } = Route.useParams();
  const adId = Number(adIdParam);
  const queryClient = useQueryClient();
  const thread = useGetThread(adId, partner);
  const [notice, setNotice] = useState<string | null>(null);

  // Loading the thread marked its messages as read on the server: refresh the header badge.
  useEffect(() => {
    void queryClient.invalidateQueries({ queryKey: getGetUnreadCountQueryKey() });
  }, [thread.dataUpdatedAt, queryClient]);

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

  return (
    <div className="mx-auto flex h-[calc(100vh-9rem)] max-w-3xl flex-col gap-3">
      <Card className="flex items-center gap-4 py-3">
        <AdLink ad={t.ad} />
        <PartnerLink partner={t.partner} />
        <ThreadActions adId={adId} partner={partner} thread={t} onNotice={setNotice} />
      </Card>

      {notice && <Notice>{notice}</Notice>}

      <MessageList adId={adId} partner={partner} thread={t} />

      {t.canSend ? (
        <Composer adId={adId} partner={partner} />
      ) : (
        <Notice>{t.cannotSendReason}</Notice>
      )}
    </div>
  );
}

function AdLink({ ad }: { ad: ThreadResponse['ad'] }) {
  return (
    <Link
      to="/ads/$adId"
      params={{ adId: String(ad.id) }}
      className="flex min-w-0 flex-1 items-center gap-3"
    >
      {ad.imageUrl ? (
        <img src={ad.imageUrl} alt="" className="size-12 rounded-lg object-cover" />
      ) : (
        <div className="size-12 rounded-lg bg-slate-100" />
      )}
      <div className="min-w-0">
        <p className="truncate font-medium hover:underline">{ad.title}</p>
        <p className="text-sm text-brand-700">{formatPrice(ad.price)}</p>
      </div>
    </Link>
  );
}

function PartnerLink({ partner }: { partner: ThreadResponse['partner'] }) {
  return (
    <Link
      to="/users/$userName"
      params={{ userName: partner.userName }}
      className="flex items-center gap-2"
    >
      <Avatar url={partner.avatarUrl} name={partner.userName} size={32} />
      <span className="hidden text-sm font-medium sm:inline">{partner.userName}</span>
      {partner.isAdmin && <Badge className="bg-brand-100 text-brand-800">Admin</Badge>}
    </Link>
  );
}
