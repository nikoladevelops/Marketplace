import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { ApiError, errorMessage } from '@/api/fetcher';
import { useDeleteAd, useGetAd } from '@/api/generated/endpoints/ads/ads';
import type { ContactInfo } from '@/api/generated/model';
import { ImageGallery } from '@/components/ImageGallery';
import { MapView } from '@/components/Map';
import {
  Avatar,
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Modal,
  PageSpinner,
} from '@/components/ui';
import { currentUserQuery, useCurrentUser } from '@/lib/auth';
import { formatDate, formatPrice, timeAgo } from '@/lib/format';
import { useRecentlyViewed } from '@/lib/recentlyViewed';

export const Route = createFileRoute('/ads/$adId/')({ component: AdPage });

function AdPage() {
  const id = Number(Route.useParams().adId);
  const ad = useGetAd(id);
  const { user } = useCurrentUser();
  const addRecent = useRecentlyViewed((s) => s.add);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const remove = useDeleteAd();
  const [confirmDelete, setConfirmDelete] = useState(false);

  useEffect(() => {
    if (ad.data && ad.data.owner.userName !== user?.userName) addRecent(ad.data.id);
  }, [ad.data?.id]); // eslint-disable-line react-hooks/exhaustive-deps

  if (ad.isPending) return <PageSpinner />;
  if (!ad.data) {
    return ad.error instanceof ApiError && ad.error.status === 404 ? (
      <EmptyState title="This ad is no longer available">
        It may have been sold or removed.
      </EmptyState>
    ) : (
      <ErrorBox>{errorMessage(ad.error)}</ErrorBox>
    );
  }

  const a = ad.data;
  const isOwner = user?.userName === a.owner.userName;

  async function onDelete() {
    await remove.mutateAsync({ id });
    await queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
    await navigate({ to: '/users/$userName', params: { userName: a.owner.userName } });
  }

  return (
    <div className="grid gap-8 lg:grid-cols-[1fr_22rem]">
      <div className="space-y-6">
        <ImageGallery images={a.images} title={a.title} />
        <Card className="space-y-4">
          <div className="flex flex-wrap items-center gap-2">
            <Link to="/" search={{ categoryId: a.categoryId }}>
              <Badge className="bg-brand-50 text-brand-800 hover:bg-brand-100">
                {a.categoryName}
              </Badge>
            </Link>
            <span className="text-sm text-muted">
              Posted {timeAgo(a.createdAtUtc)}
              {a.updatedAtUtc && ` · edited ${timeAgo(a.updatedAtUtc)}`}
            </span>
          </div>
          <h1 className="text-2xl font-semibold">{a.title}</h1>
          <p className="text-3xl font-bold text-brand-700">{formatPrice(a.price)}</p>
          <p className="whitespace-pre-line text-ink">{a.description}</p>
        </Card>
        {a.latitude !== null && a.longitude !== null && (
          <Card className="space-y-3">
            <h2 className="font-semibold">📍 {a.location}</h2>
            <MapView lat={a.latitude} lng={a.longitude} />
          </Card>
        )}
      </div>

      <aside className="space-y-4 lg:sticky lg:top-20 lg:self-start">
        <Card className="space-y-4">
          <Link
            to="/users/$userName"
            params={{ userName: a.owner.userName }}
            className="flex items-center gap-3"
          >
            <Avatar url={a.owner.avatarUrl} name={a.owner.userName} size={48} />
            <div>
              <p className="font-semibold hover:underline">{a.owner.userName}</p>
              <p className="text-xs text-muted">
                Member since {formatDate(a.owner.memberSinceUtc)}
              </p>
            </div>
          </Link>
          <p className="text-sm text-muted">📍 {a.location}</p>
          <Contact label="Phone" info={a.owner.phone} signedIn={!!user} />
          <Contact label="Email" info={a.owner.email} signedIn={!!user} />

          {!isOwner &&
            (user ? (
              <Link
                to="/messages/$adId/$partner"
                params={{ adId: String(a.id), partner: a.owner.userName }}
                className="block"
              >
                <Button className="w-full">💬 Message seller</Button>
              </Link>
            ) : (
              <Link to="/login" search={{ redirect: `/ads/${a.id}` }} className="block">
                <Button className="w-full">Sign in to message the seller</Button>
              </Link>
            ))}

          {a.canEdit && (
            <div className="flex gap-2 border-t border-slate-100 pt-4">
              <Link to="/ads/$adId/edit" params={{ adId: String(a.id) }} className="flex-1">
                <Button variant="secondary" className="w-full">
                  Edit
                </Button>
              </Link>
              <Button variant="danger" className="flex-1" onClick={() => setConfirmDelete(true)}>
                Delete
              </Button>
            </div>
          )}
        </Card>
      </aside>

      <Modal open={confirmDelete} onClose={() => setConfirmDelete(false)} title="Delete this ad?">
        <p className="text-sm text-muted">
          “{a.title}”, its photos and its chats will be removed permanently.
        </p>
        {remove.error && <ErrorBox>{errorMessage(remove.error)}</ErrorBox>}
        <div className="mt-6 flex justify-end gap-2">
          <Button variant="secondary" onClick={() => setConfirmDelete(false)}>
            Cancel
          </Button>
          <Button variant="danger" loading={remove.isPending} onClick={onDelete}>
            Delete ad
          </Button>
        </div>
      </Modal>
    </div>
  );
}

function Contact({
  label,
  info,
  signedIn,
}: {
  label: string;
  info: ContactInfo | null;
  signedIn: boolean;
}) {
  if (!info) return null;
  return (
    <div className="flex items-center justify-between rounded-lg bg-slate-50 px-3 py-2 text-sm">
      <span className="text-muted">{label}</span>
      {info.isCensored && !signedIn ? (
        <span title="Sign in to see the full contact">{info.value}</span>
      ) : label === 'Phone' ? (
        <a href={`tel:${info.value}`} className="font-medium text-brand-700 hover:underline">
          {info.value}
        </a>
      ) : (
        <a href={`mailto:${info.value}`} className="font-medium text-brand-700 hover:underline">
          {info.value}
        </a>
      )}
    </div>
  );
}
