import { Link, createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { useGetConversations } from '@/api/generated/endpoints/chat/chat';
import { Pagination } from '@/components/Pagination';
import { Avatar, Card, EmptyState, PageSpinner, cn } from '@/components/ui';
import { timeAgo } from '@/lib/format';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/messages/')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Inbox,
});

function Inbox() {
  const [page, setPage] = useState(1);
  const conversations = useGetConversations({ page, pageSize: 20 });

  if (conversations.isPending) return <PageSpinner />;

  return (
    <div className="mx-auto max-w-3xl space-y-4">
      <h1 className="text-2xl font-semibold">Messages</h1>
      {conversations.data?.totalCount === 0 ? (
        <EmptyState title="No conversations yet">
          Open an ad and press “Message seller” to start one.
        </EmptyState>
      ) : (
        <Card className="divide-y divide-slate-100 p-0">
          {conversations.data?.items.map((c) => (
            <Link
              key={`${c.adId}-${c.partnerUserName}`}
              to="/messages/$adId/$partner"
              params={{ adId: String(c.adId), partner: c.partnerUserName }}
              className={cn(
                'flex items-center gap-4 px-5 py-4 hover:bg-slate-50',
                c.unreadCount > 0 && 'bg-brand-50/50',
              )}
            >
              <div className="relative">
                {c.adImageUrl ? (
                  <img src={c.adImageUrl} alt="" className="size-14 rounded-lg object-cover" />
                ) : (
                  <div className="size-14 rounded-lg bg-slate-100" />
                )}
                <span className="absolute -right-2 -bottom-2">
                  <Avatar url={c.partnerAvatarUrl} name={c.partnerUserName} size={26} />
                </span>
              </div>
              <div className="min-w-0 flex-1">
                <div className="flex items-baseline justify-between gap-2">
                  <p className="truncate font-medium">{c.partnerUserName}</p>
                  <span className="shrink-0 text-xs text-muted">{timeAgo(c.lastSentAtUtc)}</span>
                </div>
                <p className="truncate text-xs text-muted">{c.adTitle}</p>
                <p
                  className={cn(
                    'truncate text-sm',
                    c.unreadCount > 0 ? 'font-semibold text-ink' : 'text-muted',
                  )}
                >
                  {c.lastMessageIsMine && 'You: '}
                  {c.lastMessage}
                </p>
              </div>
              {c.unreadCount > 0 && (
                <span className="rounded-full bg-brand-600 px-2 py-0.5 text-xs font-semibold text-white">
                  {c.unreadCount}
                </span>
              )}
            </Link>
          ))}
        </Card>
      )}
      {conversations.data && (
        <Pagination
          page={conversations.data.page}
          totalPages={conversations.data.totalPages}
          onChange={setPage}
        />
      )}
    </div>
  );
}
