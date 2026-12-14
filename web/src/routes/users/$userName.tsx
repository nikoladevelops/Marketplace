import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage, succeeded } from '@/api/fetcher';
import {
  getGetPublicProfileQueryKey,
  useGetPublicProfile,
  useGetUserAds,
} from '@/api/generated/endpoints/profiles/profiles';
import { useBlockUser, useUnblockUser } from '@/api/generated/endpoints/chat/chat';
import { AdGrid } from '@/components/AdCard';
import { ContactDetails } from '@/components/ContactDetails';
import { Pagination, useKeepPageInRange } from '@/components/Pagination';
import {
  Avatar,
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  PageSpinner,
  buttonClass,
} from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { formatDate } from '@/lib/format';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/users/$userName')({ component: ProfilePage });

// Keyed by the name: moving from one profile to another starts again at page 1.
function ProfilePage() {
  const { userName } = Route.useParams();
  return <Profile key={userName} userName={userName} />;
}

function Profile({ userName }: { userName: string }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const profile = useGetPublicProfile(userName);
  usePageTitle(userName, profile.data?.description);
  const ads = useGetUserAds(userName, { page, pageSize: 12 });
  useKeepPageInRange(page, ads.data?.totalPages, setPage);
  const { user, isAdmin } = useCurrentUser();
  const queryClient = useQueryClient();
  const block = useBlockUser();
  const unblock = useUnblockUser();

  if (profile.isPending) return <PageSpinner />;
  if (!profile.data) {
    return profile.error instanceof ApiError && profile.error.status === 404 ? (
      <EmptyState title={t('profile.notFound')} />
    ) : (
      <ErrorBox>{errorMessage(profile.error)}</ErrorBox>
    );
  }

  const p = profile.data;
  const isMe = user?.userName === p.userName;

  async function toggleBlock() {
    const request = p.isBlockedByMe
      ? unblock.mutateAsync({ userName })
      : block.mutateAsync({ userName });
    if (await succeeded(request)) {
      await queryClient.invalidateQueries({ queryKey: getGetPublicProfileQueryKey(userName) });
      // Chats with this person change too (whether messages can be sent).
      void queryClient.invalidateQueries({
        predicate: (q) => String(q.queryKey[0]).startsWith('/api/chat'),
      });
    } // otherwise the error is shown below the card
  }

  return (
    <div className="space-y-6">
      <Card className="flex flex-col gap-4 sm:flex-row sm:items-center sm:gap-6">
        <Avatar url={p.avatarUrl} name={p.userName} size={88} />
        <div className="flex-1 space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold break-all">{p.userName}</h1>
            {p.isAdmin && <Badge className="bg-brand-100 text-accent">{t('common.admin')}</Badge>}
            {p.isBanned && (
              <Badge className="bg-red-100 text-danger">{t('common.suspended')}</Badge>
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
            <Link to="/settings" className={buttonClass({ variant: 'secondary' })}>
              {t('profile.editProfile')}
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
              <Link to="/ads/new" className="inline-block py-2 text-accent hover:underline">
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
