import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import {
  getGetPublicProfileQueryKey,
  useGetPublicProfile,
  useGetUserAds,
} from '@/api/generated/endpoints/profiles/profiles';
import { useBlockUser, useUnblockUser } from '@/api/generated/endpoints/chat/chat';
import { AdGrid } from '@/components/AdCard';
import { ContactDetails } from '@/components/ContactDetails';
import { Pagination } from '@/components/Pagination';
import { Avatar, Badge, Button, Card, EmptyState, ErrorBox, PageSpinner } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { formatDate } from '@/lib/format';

export const Route = createFileRoute('/users/$userName')({ component: Profile });

function Profile() {
  const { t } = useTranslation();
  const { userName } = Route.useParams();
  const [page, setPage] = useState(1);
  const profile = useGetPublicProfile(userName);
  const ads = useGetUserAds(userName, { page, pageSize: 12 });
  const { user, isAdmin } = useCurrentUser();
  const queryClient = useQueryClient();
  const block = useBlockUser();
  const unblock = useUnblockUser();

  if (profile.isPending) return <PageSpinner />;
  if (!profile.data) return <EmptyState title={t('profile.notFound')} />;

  const p = profile.data;
  const isMe = user?.userName === p.userName;

  async function toggleBlock() {
    if (p.isBlockedByMe) await unblock.mutateAsync({ userName });
    else await block.mutateAsync({ userName });
    await queryClient.invalidateQueries({ queryKey: getGetPublicProfileQueryKey(userName) });
  }

  return (
    <div className="space-y-6">
      <Card className="flex flex-col gap-4 sm:flex-row sm:items-center sm:gap-6">
        <Avatar url={p.avatarUrl} name={p.userName} size={88} />
        <div className="flex-1 space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold break-all">{p.userName}</h1>
            {p.isAdmin && (
              <Badge className="bg-brand-100 text-brand-800">{t('common.admin')}</Badge>
            )}
            {p.isBanned && (
              <Badge className="bg-red-100 text-red-700">{t('common.suspended')}</Badge>
            )}
          </div>
          <p className="text-sm text-muted">
            {t('profile.memberSince', { date: formatDate(p.memberSinceUtc) })}
          </p>
          {p.description && (
            <p className="max-w-2xl break-words whitespace-pre-line">{p.description}</p>
          )}
          <div className="max-w-sm">
            <ContactDetails userName={p.userName} phone={p.phone} email={p.email} />
          </div>
        </div>
        <div className="flex gap-2">
          {isMe && (
            <Link to="/settings">
              <Button variant="secondary">{t('profile.editProfile')}</Button>
            </Link>
          )}
          {user && !isMe && !p.isAdmin && (
            <Button
              variant={p.isBlockedByMe ? 'secondary' : 'ghost'}
              onClick={toggleBlock}
              loading={block.isPending || unblock.isPending}
            >
              {p.isBlockedByMe ? t('profile.unblock') : t('profile.block')}
            </Button>
          )}
        </div>
      </Card>
      {(block.error || unblock.error) && (
        <ErrorBox>{errorMessage(block.error ?? unblock.error)}</ErrorBox>
      )}

      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="text-lg font-semibold">
            {isMe ? t('profile.myAds') : t('profile.ads')}{' '}
            {ads.data && <span className="text-muted">({ads.data.totalCount})</span>}
          </h2>
          {isMe && user && (
            <span className="text-sm text-muted">
              {t('profile.used', { count: user.adCount, max: user.maxAds })}
            </span>
          )}
        </div>
        {p.isBanned && !isMe && !isAdmin ? (
          <EmptyState title={t('profile.adsHidden')} />
        ) : ads.data?.totalCount === 0 ? (
          <EmptyState title={isMe ? t('profile.noAdsMine') : t('profile.noAds')}>
            {isMe && (
              <Link to="/ads/new" className="text-brand-700 hover:underline">
                {t('profile.createFirst')}
              </Link>
            )}
          </EmptyState>
        ) : (
          <AdGrid ads={ads.data?.items} loading={ads.isPending} />
        )}
        {ads.data && (
          <Pagination page={ads.data.page} totalPages={ads.data.totalPages} onChange={setPage} />
        )}
      </section>
    </div>
  );
}
