import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { AdSummary } from '@/api/generated/model';
import { useCurrentUser } from '@/lib/auth';
import { formatPrice, timeAgo } from '@/lib/format';
import { SaveButton } from './SaveButton';
import { PageSpinner } from './ui';

export function AdCard({ ad }: { ad: AdSummary }) {
  const { t } = useTranslation();
  const { user } = useCurrentUser();
  // The ♥ sits next to the link, not inside it: a button inside a link is invalid HTML.
  return (
    <div className="relative">
      <Link
        to="/ads/$adId"
        params={{ adId: String(ad.id) }}
        className="group flex h-full flex-col overflow-hidden rounded-2xl bg-card shadow-sm ring-1 ring-line/70 transition hover:-translate-y-0.5 hover:shadow-md"
      >
        <div className="aspect-[4/3] overflow-hidden bg-fill">
          {ad.imageUrl ? (
            <img
              src={ad.imageUrl}
              alt=""
              loading="lazy"
              className="size-full object-cover transition duration-300 group-hover:scale-105"
            />
          ) : (
            <div className="flex size-full items-center justify-center text-sm text-muted">
              {t('common.noPhoto')}
            </div>
          )}
        </div>
        <div className="flex flex-1 flex-col gap-1 p-3">
          <p className="text-base font-semibold text-ink sm:text-lg">{formatPrice(ad.price)}</p>
          {/* break-words: one long word ("XXXXXXXX…") must wrap instead of widening the card on a phone. */}
          <h3 className="line-clamp-2 text-sm break-words text-ink">{ad.title}</h3>
          <p className="mt-auto truncate pt-2 text-xs text-muted">
            {ad.location} · {timeAgo(ad.createdAtUtc)}
          </p>
        </div>
      </Link>
      {user?.userName !== ad.ownerUserName && (
        <SaveButton adId={ad.id} className="absolute top-2 right-2" />
      )}
    </div>
  );
}

export function AdGrid({ ads, loading }: { ads: AdSummary[] | undefined; loading?: boolean }) {
  if (loading && !ads) return <PageSpinner />;
  return (
    <div className="grid grid-cols-2 gap-3 sm:gap-4 md:grid-cols-3 xl:grid-cols-4">
      {ads?.map((ad) => (
        <AdCard key={ad.id} ad={ad} />
      ))}
    </div>
  );
}

// A horizontal, scrollable row of cards ("Recently viewed", "Recommended for you").
export function AdStrip({
  title,
  ads,
  action,
}: {
  title: string;
  ads: AdSummary[];
  action?: React.ReactNode;
}) {
  if (ads.length === 0) return null;
  return (
    <section className="space-y-3">
      <div className="flex items-center justify-between">
        <h2 className="text-lg font-semibold">{title}</h2>
        {action}
      </div>
      <div className="-mx-1 flex snap-x gap-4 overflow-x-auto px-1 pb-2">
        {ads.map((ad) => (
          <div key={ad.id} className="w-40 shrink-0 snap-start sm:w-52">
            <AdCard ad={ad} />
          </div>
        ))}
      </div>
    </section>
  );
}
