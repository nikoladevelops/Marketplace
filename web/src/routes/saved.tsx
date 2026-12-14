import { createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useGetSavedAds } from '@/api/generated/endpoints/saved/saved';
import { AdGrid } from '@/components/AdCard';
import { Pagination, useKeepPageInRange } from '@/components/Pagination';
import { EmptyState, ErrorBox, PageSpinner } from '@/components/ui';
import { requireUser } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/saved')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Saved,
});

function Saved() {
  const { t } = useTranslation();
  usePageTitle(t('saved.title'));
  const [page, setPage] = useState(1);
  const saved = useGetSavedAds({ page, pageSize: 24 }, { query: { placeholderData: (p) => p } });
  useKeepPageInRange(page, saved.data?.totalPages, setPage);

  if (saved.isPending) return <PageSpinner />;
  if (saved.isError) return <ErrorBox>{errorMessage(saved.error)}</ErrorBox>;

  const { items, totalCount, totalPages } = saved.data;

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">
        {t('saved.title')} {totalCount > 0 && <span className="text-muted">({totalCount})</span>}
      </h1>
      {totalCount === 0 ? (
        <EmptyState title={t('saved.empty')}>{t('saved.emptyHint')}</EmptyState>
      ) : (
        <AdGrid ads={items} />
      )}
      <Pagination page={saved.data.page} totalPages={totalPages} onChange={setPage} />
    </div>
  );
}
