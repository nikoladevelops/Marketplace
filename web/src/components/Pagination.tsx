import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { Button } from './ui';

// For lists whose page is kept in component state. When the last item of the last page goes away
// (a resolved report, a deleted user, an unsaved ad) that page is empty, and with one page left the
// buttons below are gone too: the user was stuck. This moves back to the last page that has items.
export function useKeepPageInRange(
  page: number,
  totalPages: number | undefined,
  setPage: (page: number) => void,
) {
  useEffect(() => {
    if (totalPages !== undefined && page > Math.max(1, totalPages))
      setPage(Math.max(1, totalPages));
  }, [page, totalPages, setPage]);
}

export function Pagination({
  page,
  totalPages,
  onChange,
}: {
  page: number;
  totalPages: number;
  onChange: (page: number) => void;
}) {
  const { t } = useTranslation();
  if (totalPages <= 1) return null;

  // The buttons sit below the list: without scrolling up, the new page would open at its end.
  const go = (to: number) => {
    onChange(to);
    window.scrollTo({ top: 0 });
  };

  return (
    <nav className="flex items-center justify-center gap-3 pt-6" aria-label={t('pagination.label')}>
      {/* On the narrowest phones only the arrows: "← Предишна  Страница 1 от 2  Следваща →" did not fit. */}
      <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => go(page - 1)}>
        ← <span className="max-[359px]:sr-only">{t('pagination.previous')}</span>
      </Button>
      <span className="text-sm text-muted">
        {t('pagination.page', { page, total: totalPages })}
      </span>
      <Button
        variant="secondary"
        size="sm"
        disabled={page >= totalPages}
        onClick={() => go(page + 1)}
      >
        <span className="max-[359px]:sr-only">{t('pagination.next')}</span> →
      </Button>
    </nav>
  );
}
