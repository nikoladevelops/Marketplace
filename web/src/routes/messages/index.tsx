import { Link, createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useGetConversations } from '@/api/generated/endpoints/chat/chat';
import { Pagination, useKeepPageInRange } from '@/components/Pagination';
import { Avatar, Card, EmptyState, ErrorBox, PageSpinner, cn } from '@/components/ui';
import { timeAgo } from '@/lib/format';
import { requireUser } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/messages/')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Inbox,
});

function Inbox() {
  const { t } = useTranslation();
  usePageTitle(t('inbox.title'));
  const [page, setPage] = useState(1);
  const conversations = useGetConversations({ page, pageSize: 20 });
  useKeepPageInRange(page, conversations.data?.totalPages, setPage);

  if (conversations.isPending) return <PageSpinner />;
  if (conversations.isError) return <ErrorBox>{errorMessage(conversations.error)}</ErrorBox>;

  return (
    <div className="mx-auto max-w-3xl space-y-4">
      <h1 className="text-2xl font-semibold">{t('inbox.title')}</h1>
      {conversations.data?.totalCount === 0 ? (
        <EmptyState title={t('inbox.empty')}>{t('inbox.emptyHint')}</EmptyState>
      ) : (
        <Card className="divide-y divide-line-soft p-0">
          {conversations.data?.items.map((c) => (
            <Link
              key={`${c.adId}-${c.partnerUserName}`}
              to="/messages/$adId/$partner"
              params={{ adId: String(c.adId), partner: c.partnerUserName }}
              className={cn(
                'flex items-center gap-3 px-4 py-3 hover:bg-subtle sm:gap-4 sm:px-5 sm:py-4',
                c.unreadCount > 0 && 'bg-brand-50/50',
              )}
            >
              <div className="relative shrink-0">
                {c.adImageUrl ? (
                  <img src={c.adImageUrl} alt="" className="size-14 rounded-lg object-cover" />
                ) : (
                  <div className="size-14 rounded-lg bg-fill" />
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
                  {c.lastMessageIsMine && t('inbox.you')}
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
