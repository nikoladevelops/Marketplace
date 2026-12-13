import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage } from '@/api/fetcher';
import { useDeleteAd, useGetAd } from '@/api/generated/endpoints/ads/ads';
import { ContactDetails } from '@/components/ContactDetails';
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
import { useCategoryName } from '@/i18n';
import { currentUserQuery, useCurrentUser } from '@/lib/auth';
import { formatDate, formatPrice, timeAgo } from '@/lib/format';
import { useRecentlyViewed } from '@/lib/recentlyViewed';

export const Route = createFileRoute('/ads/$adId/')({ component: AdPage });

function AdPage() {
  const { t } = useTranslation();
  const categoryName = useCategoryName();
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
      <EmptyState title={t('ad.unavailable')}>{t('ad.unavailableHint')}</EmptyState>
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

  // Phones show gallery, details, seller, map from top to bottom; wide screens keep the seller
  // card in a sticky column on the right.
  return (
    <div className="grid gap-5 lg:grid-cols-[1fr_22rem] lg:gap-8">
      <div className="space-y-5 lg:col-start-1">
        <ImageGallery images={a.images} title={a.title} />
        <Card className="space-y-4">
          <div className="flex flex-wrap items-center gap-2">
            <Link to="/" search={{ categoryId: a.categoryId }}>
              <Badge className="bg-brand-50 text-brand-800 hover:bg-brand-100">
                {categoryName(a.categoryName)}
              </Badge>
            </Link>
            <span className="text-sm text-muted">
              {t('ad.posted', { time: timeAgo(a.createdAtUtc) })}
              {a.updatedAtUtc && ` · ${t('ad.edited', { time: timeAgo(a.updatedAtUtc) })}`}
            </span>
          </div>
          <h1 className="text-xl font-semibold break-words sm:text-2xl">{a.title}</h1>
          <p className="text-2xl font-bold text-brand-700 sm:text-3xl">{formatPrice(a.price)}</p>
          <p className="leading-relaxed break-words whitespace-pre-line text-ink">
            {a.description}
          </p>
        </Card>
      </div>

      <aside className="space-y-4 lg:sticky lg:top-20 lg:col-start-2 lg:row-span-2 lg:row-start-1 lg:self-start">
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
                {t('ad.memberSince', { date: formatDate(a.owner.memberSinceUtc) })}
              </p>
            </div>
          </Link>
          <p className="text-sm text-muted">📍 {a.location}</p>
          <ContactDetails userName={a.owner.userName} phone={a.owner.phone} email={a.owner.email} />

          {!isOwner &&
            (user ? (
              <Link
                to="/messages/$adId/$partner"
                params={{ adId: String(a.id), partner: a.owner.userName }}
                className="block"
              >
                <Button className="w-full">💬 {t('ad.messageSeller')}</Button>
              </Link>
            ) : (
              <Link to="/login" search={{ redirect: `/ads/${a.id}` }} className="block">
                <Button className="w-full">{t('ad.signInToMessage')}</Button>
              </Link>
            ))}

          {a.canEdit && (
            <div className="flex gap-2 border-t border-slate-100 pt-4">
              <Link to="/ads/$adId/edit" params={{ adId: String(a.id) }} className="flex-1">
                <Button variant="secondary" className="w-full">
                  {t('common.edit')}
                </Button>
              </Link>
              <Button variant="danger" className="flex-1" onClick={() => setConfirmDelete(true)}>
                {t('common.delete')}
              </Button>
            </div>
          )}
        </Card>
      </aside>

      {a.latitude !== null && a.longitude !== null && (
        <Card className="space-y-3 lg:col-start-1">
          <h2 className="font-semibold">📍 {a.location}</h2>
          <MapView lat={a.latitude} lng={a.longitude} />
        </Card>
      )}

      <Modal
        open={confirmDelete}
        onClose={() => setConfirmDelete(false)}
        title={t('ad.deleteTitle')}
      >
        <p className="text-sm text-muted">{t('ad.deleteText', { title: a.title })}</p>
        {remove.error && <ErrorBox>{errorMessage(remove.error)}</ErrorBox>}
        <div className="mt-6 flex justify-end gap-2">
          <Button variant="secondary" onClick={() => setConfirmDelete(false)}>
            {t('common.cancel')}
          </Button>
          <Button variant="danger" loading={remove.isPending} onClick={onDelete}>
            {t('ad.deleteConfirm')}
          </Button>
        </div>
      </Modal>
    </div>
  );
}
