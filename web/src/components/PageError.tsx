import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { Button } from './ui';

// Shown in place of a page that crashed while rendering, so the visitor keeps the header and a way
// out instead of a blank screen. The error itself is in the browser console.
export function PageError() {
  const { t } = useTranslation();
  return (
    <div className="py-24 text-center">
      <h1 className="text-2xl font-semibold">{t('layout.errorTitle')}</h1>
      <p className="mt-2 text-muted">{t('layout.errorText')}</p>
      <div className="mt-6 flex justify-center gap-3">
        <Button onClick={() => window.location.reload()}>{t('layout.reload')}</Button>
        <Link to="/" className="self-center text-brand-700 hover:underline">
          {t('common.backHome')}
        </Link>
      </div>
    </div>
  );
}
