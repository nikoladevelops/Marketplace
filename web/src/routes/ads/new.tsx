import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useCreateAd } from '@/api/generated/endpoints/ads/ads';
import { AdForm, emptyAdForm } from '@/components/AdForm';
import { Card } from '@/components/ui';
import { currentUserQuery, useCurrentUser } from '@/lib/auth';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/ads/new')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: NewAd,
});

function NewAd() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const create = useCreateAd();
  const { user } = useCurrentUser();

  if (user && user.adCount >= user.maxAds) {
    return (
      <div className="mx-auto max-w-lg py-10">
        <Card className="space-y-2 text-center">
          <h1 className="text-xl font-semibold">You reached your limit of {user.maxAds} ads</h1>
          <p className="text-muted">
            Delete an old ad or ask an administrator about Premium (40 ads).
          </p>
          <Link
            to="/users/$userName"
            params={{ userName: user.userName }}
            className="inline-block pt-2 font-medium text-brand-700 hover:underline"
          >
            Manage my ads
          </Link>
        </Card>
      </div>
    );
  }

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold">Sell something</h1>
        {user && (
          <p className="text-sm text-muted">
            You have {user.adCount} of {user.maxAds} ads.
          </p>
        )}
      </div>
      <AdForm
        initial={emptyAdForm}
        submitLabel="Publish ad"
        onSubmit={async (request) => {
          const ad = await create.mutateAsync({ data: request });
          await queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
          await navigate({ to: '/ads/$adId', params: { adId: String(ad.id) } });
        }}
      />
    </div>
  );
}
