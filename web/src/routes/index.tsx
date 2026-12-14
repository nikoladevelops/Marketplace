import { useQuery } from '@tanstack/react-query';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { useGetAdsByIds, useSearchAds } from '@/api/generated/endpoints/ads/ads';
import { getRecommendations } from '@/api/generated/endpoints/recommendations/recommendations';
import { AdSort } from '@/api/generated/model';
import { AdGrid, AdStrip } from '@/components/AdCard';
import { Pagination } from '@/components/Pagination';
import { Button, Card, EmptyState, ErrorBox, Field, Input, Select, cn } from '@/components/ui';
import { useCategories } from '@/lib/categories';
import { useRecentlyViewed } from '@/lib/recentlyViewed';
import { amount, parseHomeSearch, text, type HomeSearch } from '@/lib/search';
import { limits } from '@/lib/limits';
import { usePageTitle } from '@/lib/title';

// The filters live in the URL (?q=phone&categoryId=4), so a search can be bookmarked and shared,
// and the browser's back button works.
export const Route = createFileRoute('/')({
  validateSearch: parseHomeSearch,
  component: Home,
});

function Home() {
  const { t } = useTranslation();
  const search = Route.useSearch();
  usePageTitle(search.q ? `“${search.q}”` : null);
  const navigate = useNavigate({ from: '/' });
  const ads = useSearchAds(
    { ...search, pageSize: 24 },
    { query: { placeholderData: (previous) => previous } },
  );
  const categories = useCategories();
  const filtering = Object.values(search).some((v) => v !== undefined);
  // On phones and tablets the filters are folded away behind a button; on wide screens they are a sidebar.
  const [showFilters, setShowFilters] = useState(false);

  const update = (patch: Partial<HomeSearch>) =>
    navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }) });

  // A page past the end (an old link, ads deleted since) shows the last page instead of nothing.
  const lastPage = ads.data?.totalPages ?? 0;
  useEffect(() => {
    if (search.page && lastPage > 0 && search.page > lastPage) {
      void navigate({ search: (prev) => ({ ...prev, page: lastPage }), replace: true });
    }
  }, [search.page, lastPage, navigate]);

  return (
    <div className="space-y-8">
      {/* Every page has one main heading (search engines, screen readers). The hero shows it; without the hero it is hidden. */}
      {filtering ? (
        <h1 className="sr-only">{search.q ? `“${search.q}”` : t('home.heroTitle')}</h1>
      ) : (
        <ForYou />
      )}

      <div className="flex flex-col gap-6 lg:flex-row">
        <aside className={cn('lg:block lg:w-64 lg:shrink-0', !showFilters && 'hidden')}>
          <Filters search={search} onChange={update} />
        </aside>

        <section className="min-w-0 flex-1 space-y-4">
          {/* One scrollable row on phones, wrapped lines on bigger screens. */}
          <div className="-mx-4 flex gap-2 overflow-x-auto px-4 pb-1 sm:mx-0 sm:flex-wrap sm:px-0">
            <CategoryChip
              active={!search.categoryId}
              onClick={() => update({ categoryId: undefined })}
            >
              {t('home.all')}
            </CategoryChip>
            {categories.map((c) => (
              <CategoryChip
                key={c.id}
                active={search.categoryId === c.id}
                onClick={() => update({ categoryId: c.id })}
              >
                {c.name}
              </CategoryChip>
            ))}
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm text-muted">
              {ads.data && t('home.count', { count: ads.data.totalCount })}
              {search.q && (
                <>
                  {' '}
                  <Trans
                    i18nKey="home.forQuery"
                    values={{ query: search.q }}
                    components={{ b: <span className="font-medium text-ink" /> }}
                  />
                </>
              )}
            </p>
            {/* min-w-0 lets the list box shrink: its longest option ("Най-добро съвпадение") was wider than a phone. */}
            <div className="flex min-w-0 items-center gap-2">
              <Button
                variant="secondary"
                className="shrink-0 lg:hidden"
                aria-expanded={showFilters}
                onClick={() => setShowFilters(!showFilters)}
              >
                {t('home.showFilters')}
              </Button>
              <Select
                className="w-auto min-w-0"
                aria-label={t('home.sortLabel')}
                value={search.sort ?? ''}
                onChange={(e) =>
                  update({ sort: (e.target.value || undefined) as AdSort | undefined })
                }
              >
                <option value="">{t(search.q ? 'home.sort.Relevance' : 'home.sort.Newest')}</option>
                {Object.values(AdSort)
                  .filter((s) => s !== 'Relevance' || search.q)
                  .map((s) => (
                    <option key={s} value={s}>
                      {t(`home.sort.${s}`)}
                    </option>
                  ))}
              </Select>
            </div>
          </div>

          {ads.isError ? (
            <ErrorBox>{t('home.loadFailed')}</ErrorBox>
          ) : ads.data?.totalCount === 0 ? (
            <EmptyState title={t('home.noResults')}>{t('home.noResultsHint')}</EmptyState>
          ) : (
            <div className={cn(ads.isPlaceholderData && 'opacity-60 transition-opacity')}>
              <AdGrid ads={ads.data?.items} loading={ads.isPending} />
            </div>
          )}

          {ads.data && (
            <Pagination
              page={ads.data.page}
              totalPages={ads.data.totalPages}
              onChange={(page) => void navigate({ search: (prev) => ({ ...prev, page }) })}
            />
          )}
        </section>
      </div>
    </div>
  );
}

const CategoryChip = ({
  active,
  onClick,
  children,
}: {
  active: boolean;
  onClick: () => void;
  children: React.ReactNode;
}) => (
  <button
    type="button"
    onClick={onClick}
    aria-pressed={active}
    className={cn(
      'shrink-0 rounded-full px-3 py-1.5 text-sm whitespace-nowrap transition',
      active ? 'bg-brand-600 text-white' : 'bg-card text-ink ring-1 ring-line hover:bg-subtle',
    )}
  >
    {children}
  </button>
);

function Filters({
  search,
  onChange,
}: {
  search: HomeSearch;
  onChange: (patch: Partial<HomeSearch>) => void;
}) {
  const { t } = useTranslation();
  const [location, setLocation] = useState(search.location ?? '');
  const [minPrice, setMinPrice] = useState(search.minPrice?.toString() ?? '');
  const [maxPrice, setMaxPrice] = useState(search.maxPrice?.toString() ?? '');

  useEffect(() => {
    setLocation(search.location ?? '');
    setMinPrice(search.minPrice?.toString() ?? '');
    setMaxPrice(search.maxPrice?.toString() ?? '');
  }, [search.location, search.minPrice, search.maxPrice]);

  function apply(e: FormEvent) {
    e.preventDefault();
    onChange({ location: text(location), minPrice: amount(minPrice), maxPrice: amount(maxPrice) });
  }

  return (
    <Card className="space-y-4 lg:sticky lg:top-20">
      <form onSubmit={apply} className="space-y-4">
        <h2 className="font-semibold">{t('home.filters')}</h2>
        <Field label={t('home.location')}>
          <Input
            value={location}
            maxLength={limits.adLocation}
            onChange={(e) => setLocation(e.target.value)}
            placeholder={t('home.locationPlaceholder')}
          />
        </Field>
        <div className="space-y-1.5">
          <span className="text-sm font-medium">{t('home.price')}</span>
          <div className="flex items-center gap-2">
            <Input
              inputMode="decimal"
              autoComplete="off"
              maxLength={13}
              value={minPrice}
              onChange={(e) => setMinPrice(e.target.value)}
              placeholder={t('home.min')}
              aria-label={t('home.minLabel')}
            />
            <span className="text-sm text-muted">{t('home.priceTo')}</span>
            <Input
              inputMode="decimal"
              autoComplete="off"
              maxLength={13}
              value={maxPrice}
              onChange={(e) => setMaxPrice(e.target.value)}
              placeholder={t('home.max')}
              aria-label={t('home.maxLabel')}
            />
          </div>
        </div>
        <div className="flex gap-2">
          <Button type="submit" className="flex-1">
            {t('home.apply')}
          </Button>
          <Button
            variant="ghost"
            onClick={() =>
              onChange({
                q: undefined,
                categoryId: undefined,
                location: undefined,
                minPrice: undefined,
                maxPrice: undefined,
                sort: undefined,
              })
            }
          >
            {t('home.reset')}
          </Button>
        </div>
      </form>
    </Card>
  );
}

// "Recently viewed" and "Recommended for you", both driven by the ids this browser remembers.
function ForYou() {
  const { t } = useTranslation();
  const { ids, keepOnly, clear } = useRecentlyViewed();
  const recent = useGetAdsByIds({ ids }, { query: { enabled: ids.length > 0 } });
  const recommended = useQuery({
    queryKey: ['recommendations', ids],
    queryFn: () => getRecommendations({ viewedAdIds: ids, limit: 15 }),
    enabled: ids.length > 0,
    staleTime: 5 * 60_000,
  });

  // Forget ads that were deleted or hidden since we viewed them.
  useEffect(() => {
    if (recent.data && recent.data.length !== ids.length) keepOnly(recent.data.map((a) => a.id));
  }, [recent.data]); // eslint-disable-line react-hooks/exhaustive-deps

  if (ids.length === 0) {
    return (
      <div className="rounded-3xl bg-gradient-to-br from-brand-600 to-brand-800 px-6 py-8 text-white sm:px-8 sm:py-10">
        <h1 className="text-2xl font-bold text-balance sm:text-3xl">{t('home.heroTitle')}</h1>
        <p className="mt-2 max-w-xl text-white/85">{t('home.heroText')}</p>
      </div>
    );
  }

  return (
    <div className="space-y-8">
      <h1 className="sr-only">{t('home.heroTitle')}</h1>
      <AdStrip
        title={t('home.recentlyViewed')}
        ads={recent.data ?? []}
        action={
          <Button variant="ghost" size="sm" onClick={clear}>
            {t('home.clear')}
          </Button>
        }
      />
      <AdStrip title={t('home.recommended')} ads={recommended.data ?? []} />
    </div>
  );
}
