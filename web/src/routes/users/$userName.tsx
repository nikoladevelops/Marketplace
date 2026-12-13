import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { errorMessage } from '@/api/fetcher';
import {
  getGetPublicProfileQueryKey,
  useGetPublicProfile,
  useGetUserAds,
} from '@/api/generated/endpoints/profiles/profiles';
import { useBlockUser, useUnblockUser } from '@/api/generated/endpoints/chat/chat';
import { AdGrid } from '@/components/AdCard';
import { Pagination } from '@/components/Pagination';
import { Avatar, Badge, Button, Card, EmptyState, ErrorBox, PageSpinner } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { formatDate } from '@/lib/format';

export const Route = createFileRoute('/users/$userName')({ component: Profile });

function Profile() {
  const { userName } = Route.useParams();
  const [page, setPage] = useState(1);
  const profile = useGetPublicProfile(userName);
  const ads = useGetUserAds(userName, { page, pageSize: 12 });
  const { user, isAdmin } = useCurrentUser();
  const queryClient = useQueryClient();
  const block = useBlockUser();
  const unblock = useUnblockUser();

  if (profile.isPending) return <PageSpinner />;
  if (!profile.data) return <EmptyState title="User not found" />;

  const p = profile.data;
  const isMe = user?.userName === p.userName;

  async function toggleBlock() {
    if (p.isBlockedByMe) await unblock.mutateAsync({ userName });
    else await block.mutateAsync({ userName });
    await queryClient.invalidateQueries({ queryKey: getGetPublicProfileQueryKey(userName) });
  }

  return (
    <div className="space-y-6">
      <Card className="flex flex-col gap-6 sm:flex-row sm:items-center">
        <Avatar url={p.avatarUrl} name={p.userName} size={88} />
        <div className="flex-1 space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold">{p.userName}</h1>
            {p.isAdmin && <Badge className="bg-brand-100 text-brand-800">Admin</Badge>}
            {p.isBanned && <Badge className="bg-red-100 text-red-700">Suspended</Badge>}
          </div>
          <p className="text-sm text-muted">Member since {formatDate(p.memberSinceUtc)}</p>
          {p.description && <p className="max-w-2xl whitespace-pre-line">{p.description}</p>}
          <div className="flex flex-wrap gap-4 text-sm">
            {p.phone && <span>📞 {p.phone.value}</span>}
            {p.email && <span>✉️ {p.email.value}</span>}
            {(p.phone?.isCensored || p.email?.isCensored) && (
              <Link
                to="/login"
                search={{ redirect: `/users/${p.userName}` }}
                className="text-brand-700 hover:underline"
              >
                Sign in to see contact details
              </Link>
            )}
          </div>
        </div>
        <div className="flex gap-2">
          {isMe && (
            <Link to="/settings">
              <Button variant="secondary">Edit profile</Button>
            </Link>
          )}
          {user && !isMe && !p.isAdmin && (
            <Button
              variant={p.isBlockedByMe ? 'secondary' : 'ghost'}
              onClick={toggleBlock}
              loading={block.isPending || unblock.isPending}
            >
              {p.isBlockedByMe ? 'Unblock' : 'Block user'}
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
            {isMe ? 'My ads' : 'Ads'}{' '}
            {ads.data && <span className="text-muted">({ads.data.totalCount})</span>}
          </h2>
          {isMe && user && (
            <span className="text-sm text-muted">
              {user.adCount} / {user.maxAds} used
            </span>
          )}
        </div>
        {p.isBanned && !isMe && !isAdmin ? (
          <EmptyState title="This user's ads are hidden." />
        ) : ads.data?.totalCount === 0 ? (
          <EmptyState title={isMe ? 'You have no ads yet' : 'No ads yet'}>
            {isMe && (
              <Link to="/ads/new" className="text-brand-700 hover:underline">
                Create your first ad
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
