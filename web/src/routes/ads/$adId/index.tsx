import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage, succeeded } from '@/api/fetcher';
import { getGetAdQueryKey, useDeleteAd, useGetAd } from '@/api/generated/endpoints/ads/ads';
import { ContactDetails } from '@/components/ContactDetails';
import { SaveButton } from '@/components/SaveButton';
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
  buttonClass,
} from '@/components/ui';
import { useCategoryName } from '@/i18n';
import { refreshAdLists } from '@/lib/ads';
import { useCurrentUser } from '@/lib/auth';
import { formatDate, formatPrice, timeAgo } from '@/lib/format';
import { useRecentlyViewed } from '@/lib/recentlyViewed';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/ads/$adId/')({ component: AdPage });

function AdPage() {
  const { t } = useTranslation();
  const categoryName = useCategoryName();
  const id = Number(Route.useParams().adId);
  const ad = useGetAd(id);
  usePageTitle(ad.data?.title, ad.data?.description);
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
    if (!(await succeeded(remove.mutateAsync({ id })))) return; // the error is shown in the dialog
    // Away first: reloading this ad while it is still on screen would flash "unavailable".
    await navigate({ to: '/users/$userName', params: { userName: a.owner.userName } });
    queryClient.removeQueries({ queryKey: getGetAdQueryKey(id) });
    void refreshAdLists(queryClient);
  }

  // Phones show gallery, details, seller, map from top to bottom; wide screens keep the seller
  // card in a sticky column on the right.
  return (
    <div className="grid gap-5 lg:grid-cols-[1fr_22rem] lg:gap-8">
      {/* min-w-0: a grid column must never grow wider than the screen because of its content. */}
      <div className="min-w-0 space-y-5 lg:col-start-1">
        <ImageGallery images={a.images} title={a.title} />
        <Card className="space-y-4">
          <div className="flex flex-wrap items-center gap-2">
            <Link to="/" search={{ categoryId: a.categoryId }} className="py-1">
              <Badge className="bg-brand-50 text-accent hover:bg-brand-100">
                {categoryName(a.categoryName)}
              </Badge>
            </Link>
            <span className="text-sm text-muted">
              {t('ad.posted', { time: timeAgo(a.createdAtUtc) })}
              {a.updatedAtUtc && ` · ${t('ad.edited', { time: timeAgo(a.updatedAtUtc) })}`}
            </span>
          </div>
          <div className="flex items-start justify-between gap-3">
            <h1 className="text-xl font-semibold break-words sm:text-2xl">{a.title}</h1>
            {!isOwner && <SaveButton adId={a.id} className="shrink-0" />}
          </div>
          <p className="text-2xl font-bold text-accent sm:text-3xl">{formatPrice(a.price)}</p>
          <p className="leading-relaxed break-words whitespace-pre-line text-ink">
            {a.description}
          </p>
        </Card>
      </div>

      <aside className="min-w-0 space-y-4 lg:sticky lg:top-20 lg:col-start-2 lg:row-span-2 lg:row-start-1 lg:self-start">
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
                className={buttonClass({ className: 'w-full' })}
              >
                💬 {t('ad.messageSeller')}
              </Link>
            ) : (
              <Link
                to="/login"
                search={{ redirect: `/ads/${a.id}` }}
                className={buttonClass({ className: 'w-full' })}
              >
                {t('ad.signInToMessage')}
              </Link>
            ))}

          {a.canEdit && (
            <div className="flex gap-2 border-t border-line-soft pt-4">
              <Link
                to="/ads/$adId/edit"
                params={{ adId: String(a.id) }}
                className={buttonClass({ variant: 'secondary', className: 'flex-1' })}
              >
                {t('common.edit')}
              </Link>
              <Button variant="danger" className="flex-1" onClick={() => setConfirmDelete(true)}>
                {t('common.delete')}
              </Button>
            </div>
          )}
        </Card>
      </aside>

      {a.latitude != null && a.longitude != null && (
        <Card className="space-y-3 lg:col-start-1">
          <h2 className="font-semibold">📍 {a.location}</h2>
          <MapView lat={a.latitude} lng={a.longitude} />
        </Card>
      )}

      <Modal
        open={confirmDelete}
        onClose={() => {
          // The next time the dialog opens, an old refusal must not greet the user.
          remove.reset();
          setConfirmDelete(false);
        }}
        title={t('ad.deleteTitle')}
      >
        <p className="text-sm text-muted">{t('ad.deleteText', { title: a.title })}</p>
        {remove.error && <ErrorBox>{errorMessage(remove.error)}</ErrorBox>}
        <div className="mt-6 flex justify-end gap-2">
          <Button
            variant="secondary"
            onClick={() => {
              remove.reset();
              setConfirmDelete(false);
            }}
          >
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
