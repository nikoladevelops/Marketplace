import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { useCreateAd } from '@/api/generated/endpoints/ads/ads';
import { AdForm, emptyAdForm } from '@/components/AdForm';
import { Card } from '@/components/ui';
import { refreshAdLists } from '@/lib/ads';
import { useCurrentUser } from '@/lib/auth';
import { requireUser } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/ads/new')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: NewAd,
});

function NewAd() {
  const { t } = useTranslation();
  usePageTitle(t('ad.newTitle'));
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const create = useCreateAd();
  const { user } = useCurrentUser();

  if (user && user.adCount >= user.maxAds) {
    return (
      <div className="mx-auto max-w-lg py-10">
        <Card className="space-y-2 text-center">
          <h1 className="text-xl font-semibold">{t('ad.limitTitle', { max: user.maxAds })}</h1>
          <p className="text-muted">{t('ad.limitText')}</p>
          <Link
            to="/users/$userName"
            params={{ userName: user.userName }}
            className="inline-block pt-2 font-medium text-accent hover:underline"
          >
            {t('ad.manageAds')}
          </Link>
        </Card>
      </div>
    );
  }

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold">{t('ad.newTitle')}</h1>
        {user && (
          <p className="text-sm text-muted">
            {t('ad.usage', { count: user.adCount, max: user.maxAds })}
          </p>
        )}
      </div>
      <AdForm
        initial={emptyAdForm}
        submitLabel={t('ad.publish')}
        onSubmit={async (request) => {
          const ad = await create.mutateAsync({ data: request });
          await navigate({ to: '/ads/$adId', params: { adId: String(ad.id) } });
          void refreshAdLists(queryClient);
        }}
      />
    </div>
  );
}
