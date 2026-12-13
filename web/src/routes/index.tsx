import { useQuery } from '@tanstack/react-query';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { useGetAdsByIds, useSearchAds } from '@/api/generated/endpoints/ads/ads';
import { useGetCategories } from '@/api/generated/endpoints/categories/categories';
import { getRecommendations } from '@/api/generated/endpoints/recommendations/recommendations';
import { AdSort, type SearchAdsParams } from '@/api/generated/model';
import { AdGrid, AdStrip } from '@/components/AdCard';
import { Pagination } from '@/components/Pagination';
import { Button, Card, EmptyState, ErrorBox, Input, Select, cn } from '@/components/ui';
import { useRecentlyViewed } from '@/lib/recentlyViewed';

type HomeSearch = Omit<SearchAdsParams, 'pageSize'>;

const sortLabels: Record<AdSort, string> = {
  Newest: 'Newest first',
  Oldest: 'Oldest first',
  Cheapest: 'Price: low to high',
  MostExpensive: 'Price: high to low',
  Relevance: 'Best match',
};

const num = (v: unknown) =>
  v === undefined || v === '' || Number.isNaN(Number(v)) ? undefined : Number(v);
const str = (v: unknown) => (typeof v === 'string' && v.trim() ? v.trim() : undefined);

// The filters live in the URL (?q=phone&categoryId=4), so a search can be bookmarked and shared,
// and the browser's back button works.
export const Route = createFileRoute('/')({
  validateSearch: (s: Record<string, unknown>): HomeSearch => ({
    q: str(s.q),
    categoryId: num(s.categoryId),
    location: str(s.location),
    minPrice: num(s.minPrice),
    maxPrice: num(s.maxPrice),
    sort: Object.values(AdSort).includes(s.sort as AdSort) ? (s.sort as AdSort) : undefined,
    page: num(s.page),
  }),
  component: Home,
});

function Home() {
  const search = Route.useSearch();
  const navigate = useNavigate({ from: '/' });
  const ads = useSearchAds(
    { ...search, pageSize: 24 },
    { query: { placeholderData: (previous) => previous } },
  );
  const categories = useGetCategories();
  const filtering = Object.values(search).some((v) => v !== undefined);

  const update = (patch: Partial<HomeSearch>) =>
    navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }) });

  return (
    <div className="space-y-8">
      {!filtering && <ForYou />}

      <div className="flex flex-col gap-6 lg:flex-row">
        <aside className="lg:w-64 lg:shrink-0">
          <Filters search={search} onChange={update} />
        </aside>

        <section className="min-w-0 flex-1 space-y-4">
          <div className="flex flex-wrap gap-2">
            <CategoryChip
              active={!search.categoryId}
              onClick={() => update({ categoryId: undefined })}
            >
              All
            </CategoryChip>
            {categories.data?.map((c) => (
              <CategoryChip
                key={c.id}
                active={search.categoryId === c.id}
                onClick={() => update({ categoryId: c.id })}
              >
                {c.name}
              </CategoryChip>
            ))}
          </div>

          <div className="flex items-center justify-between gap-4">
            <p className="text-sm text-muted">
              {ads.data
                ? `${ads.data.totalCount} ${ads.data.totalCount === 1 ? 'ad' : 'ads'}`
                : ' '}
              {search.q && (
                <>
                  {' '}
                  for <span className="font-medium text-ink">“{search.q}”</span>
                </>
              )}
            </p>
            <Select
              className="w-auto"
              value={search.sort ?? ''}
              onChange={(e) =>
                update({ sort: (e.target.value || undefined) as AdSort | undefined })
              }
            >
              <option value="">{search.q ? 'Best match' : 'Newest first'}</option>
              {Object.values(AdSort)
                .filter((s) => s !== 'Relevance' || search.q)
                .map((s) => (
                  <option key={s} value={s}>
                    {sortLabels[s]}
                  </option>
                ))}
            </Select>
          </div>

          {ads.isError ? (
            <ErrorBox>Could not load ads. Is the API running?</ErrorBox>
          ) : ads.data?.totalCount === 0 ? (
            <EmptyState title="No ads match your search">
              Try another word, a wider price range or a different category.
            </EmptyState>
          ) : (
            <div className={cn(ads.isPlaceholderData && 'opacity-60 transition-opacity')}>
              <AdGrid ads={ads.data?.items} loading={ads.isPending} />
            </div>
          )}

          {ads.data && (
            <Pagination
              page={ads.data.page}
              totalPages={ads.data.totalPages}
              onChange={(page) => {
                void navigate({ search: (prev) => ({ ...prev, page }) });
                window.scrollTo({ top: 0, behavior: 'smooth' });
              }}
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
    onClick={onClick}
    className={cn(
      'rounded-full px-3 py-1.5 text-sm transition',
      active
        ? 'bg-brand-600 text-white'
        : 'bg-white text-ink ring-1 ring-slate-200 hover:bg-slate-50',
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
    onChange({ location: str(location), minPrice: num(minPrice), maxPrice: num(maxPrice) });
  }

  return (
    <Card className="space-y-4 lg:sticky lg:top-20">
      <form onSubmit={apply} className="space-y-4">
        <h2 className="font-semibold">Filters</h2>
        <label className="block space-y-1.5">
          <span className="text-sm font-medium">Location</span>
          <Input
            value={location}
            onChange={(e) => setLocation(e.target.value)}
            placeholder="e.g. Sofia"
          />
        </label>
        <div className="space-y-1.5">
          <span className="text-sm font-medium">Price (EUR)</span>
          <div className="flex items-center gap-2">
            <Input
              type="number"
              min={0}
              value={minPrice}
              onChange={(e) => setMinPrice(e.target.value)}
              placeholder="Min"
              aria-label="Minimum price"
            />
            <span className="text-muted">–</span>
            <Input
              type="number"
              min={0}
              value={maxPrice}
              onChange={(e) => setMaxPrice(e.target.value)}
              placeholder="Max"
              aria-label="Maximum price"
            />
          </div>
        </div>
        <div className="flex gap-2">
          <Button type="submit" className="flex-1">
            Apply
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
            Reset
          </Button>
        </div>
      </form>
    </Card>
  );
}

// "Recently viewed" and "Recommended for you", both driven by the ids this browser remembers.
function ForYou() {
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
      <div className="rounded-3xl bg-gradient-to-br from-brand-600 to-brand-800 px-8 py-10 text-white">
        <h1 className="text-3xl font-bold">Buy and sell near you</h1>
        <p className="mt-2 max-w-xl text-brand-100">
          Phones, furniture, bikes and more from people in your city. Selling takes a minute: snap a
          photo and let AI write the listing.
        </p>
      </div>
    );
  }

  return (
    <div className="space-y-8">
      <AdStrip
        title="Recently viewed"
        ads={recent.data ?? []}
        action={
          <Button variant="ghost" size="sm" onClick={clear}>
            Clear
          </Button>
        }
      />
      <AdStrip title="Recommended for you" ads={recommended.data ?? []} />
    </div>
  );
}
