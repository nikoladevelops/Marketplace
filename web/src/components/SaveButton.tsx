import { useLocation, useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useSavedAds } from '@/lib/saved';
import { cn } from './ui';

// The ♥ on ad cards and ad pages. Visitors are sent to sign in first.
export function SaveButton({ adId, className }: { adId: number; className?: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { pathname, searchStr } = useLocation();
  const { isSaved, toggle, signedIn } = useSavedAds();
  const [error, setError] = useState<string | null>(null);
  const saved = isSaved(adId);

  // The message floats over the card: it goes away by itself instead of staying there for good.
  useEffect(() => {
    if (!error) return;
    const timer = setTimeout(() => setError(null), 4000);
    return () => clearTimeout(timer);
  }, [error]);

  function onClick(e: React.MouseEvent) {
    // The button sits on top of a card link: the click must not open the ad.
    e.preventDefault();
    e.stopPropagation();
    if (!signedIn) {
      void navigate({ to: '/login', search: { redirect: pathname + searchStr } });
      return;
    }
    setError(null);
    toggle(adId).catch((err: unknown) => setError(errorMessage(err)));
  }

  return (
    <span className={cn('relative inline-flex', className)}>
      <button
        type="button"
        onClick={onClick}
        aria-pressed={saved}
        aria-label={saved ? t('saved.remove') : t('saved.add')}
        title={saved ? t('saved.remove') : t('saved.add')}
        className="flex size-9 items-center justify-center rounded-full bg-card/90 shadow-sm ring-1 ring-line backdrop-blur transition hover:scale-110 focus-visible:outline-2 focus-visible:outline-brand-500"
      >
        <svg
          viewBox="0 0 24 24"
          aria-hidden
          className={cn('size-5', saved ? 'fill-red-500 stroke-red-500' : 'fill-none stroke-ink')}
          strokeWidth={2}
        >
          <path d="M12 21s-7.5-4.6-9.6-9.2C.9 8.4 3 4.5 6.8 4.5c2.1 0 3.6 1.1 5.2 3 1.6-1.9 3.1-3 5.2-3 3.8 0 5.9 3.9 4.4 7.3C19.5 16.4 12 21 12 21z" />
        </svg>
      </button>
      {error && (
        <span
          role="alert"
          className="absolute top-full right-0 z-10 mt-1 w-48 rounded-lg bg-card p-2 text-xs text-danger shadow-lg ring-1 ring-line"
        >
          {error}
        </span>
      )}
    </span>
  );
}
