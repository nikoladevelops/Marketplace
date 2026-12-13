import type { QueryClient } from '@tanstack/react-query';
import { Link, Outlet, createRootRouteWithContext } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { Header } from '@/components/Header';
import { PageError } from '@/components/PageError';
import { ChatProvider } from '@/lib/chat';

export const Route = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  component: RootLayout,
  notFoundComponent: NotFound,
  errorComponent: PageError,
});

function RootLayout() {
  const { t } = useTranslation();
  return (
    <ChatProvider>
      <div className="flex min-h-dvh flex-col">
        <Header />
        <main className="mx-auto w-full max-w-7xl flex-1 px-4 py-5 sm:py-6">
          <Outlet />
        </main>
        <footer className="border-t border-slate-200 px-4 py-6 text-center text-xs text-muted">
          {t('layout.tagline')} ·{' '}
          <Link to="/privacy" className="hover:text-ink hover:underline">
            {t('layout.privacy')}
          </Link>
        </footer>
      </div>
    </ChatProvider>
  );
}

function NotFound() {
  const { t } = useTranslation();
  return (
    <div className="py-24 text-center">
      <h1 className="text-2xl font-semibold">{t('layout.notFound')}</h1>
      <Link to="/" className="mt-4 inline-block text-brand-700 hover:underline">
        {t('common.backHome')}
      </Link>
    </div>
  );
}
