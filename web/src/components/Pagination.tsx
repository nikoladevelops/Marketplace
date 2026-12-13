import { useTranslation } from 'react-i18next';
import { Button } from './ui';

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
  return (
    <nav className="flex items-center justify-center gap-3 pt-6" aria-label={t('pagination.label')}>
      <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => onChange(page - 1)}>
        ← {t('pagination.previous')}
      </Button>
      <span className="text-sm text-muted">
        {t('pagination.page', { page, total: totalPages })}
      </span>
      <Button
        variant="secondary"
        size="sm"
        disabled={page >= totalPages}
        onClick={() => onChange(page + 1)}
      >
        {t('pagination.next')} →
      </Button>
    </nav>
  );
}
