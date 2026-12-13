import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { getGetAdQueryKey, useGetAd, useUpdateAd } from '@/api/generated/endpoints/ads/ads';
import { AdForm } from '@/components/AdForm';
import { EmptyState, PageSpinner } from '@/components/ui';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/ads/$adId/edit')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: EditAd,
});

function EditAd() {
  const { t } = useTranslation();
  const id = Number(Route.useParams().adId);
  const ad = useGetAd(id);
  const update = useUpdateAd();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  if (ad.isPending) return <PageSpinner />;
  if (!ad.data || !ad.data.canEdit) return <EmptyState title={t('ad.cannotEdit')} />;

  const a = ad.data;

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <h1 className="text-2xl font-semibold">{t('ad.editTitle')}</h1>
      <AdForm
        submitLabel={t('ad.saveChanges')}
        initial={{
          title: a.title,
          description: a.description,
          price: String(a.price),
          location: a.location,
          categoryId: String(a.categoryId),
          coords:
            a.latitude !== null && a.longitude !== null
              ? { lat: a.latitude, lng: a.longitude }
              : null,
          images: a.images.map((i) => ({ id: i.id, url: i.url })),
        }}
        onSubmit={async (request) => {
          const updated = await update.mutateAsync({ id, data: request });
          queryClient.setQueryData(getGetAdQueryKey(id), updated);
          await navigate({ to: '/ads/$adId', params: { adId: String(id) } });
        }}
      />
    </div>
  );
}
