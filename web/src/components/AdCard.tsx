import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { AdSummary } from '@/api/generated/model';
import { formatPrice, timeAgo } from '@/lib/format';
import { Spinner } from './ui';

export function AdCard({ ad }: { ad: AdSummary }) {
  const { t } = useTranslation();
  return (
    <Link
      to="/ads/$adId"
      params={{ adId: String(ad.id) }}
      className="group flex flex-col overflow-hidden rounded-2xl bg-white shadow-sm ring-1 ring-slate-200/70 transition hover:-translate-y-0.5 hover:shadow-md"
    >
      <div className="aspect-[4/3] overflow-hidden bg-slate-100">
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
        <h3 className="line-clamp-2 text-sm text-ink">{ad.title}</h3>
        <p className="mt-auto truncate pt-2 text-xs text-muted">
          {ad.location} · {timeAgo(ad.createdAtUtc)}
        </p>
      </div>
    </Link>
  );
}

export function AdGrid({ ads, loading }: { ads: AdSummary[] | undefined; loading?: boolean }) {
  if (loading && !ads) {
    return (
      <div className="flex justify-center py-20 text-brand-600">
        <Spinner className="size-8" />
      </div>
    );
  }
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
