import type { QueryClient } from '@tanstack/react-query';
import { Link, Outlet, createRootRouteWithContext } from '@tanstack/react-router';
import { Header } from '@/components/Header';
import { ChatProvider } from '@/lib/chat';

export const Route = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  component: RootLayout,
  notFoundComponent: () => (
    <div className="py-24 text-center">
      <h1 className="text-2xl font-semibold">Page not found</h1>
      <Link to="/" className="mt-4 inline-block text-brand-700 hover:underline">
        Back to the homepage
      </Link>
    </div>
  ),
});

function RootLayout() {
  return (
    <ChatProvider>
      <div className="flex min-h-screen flex-col">
        <Header />
        <main className="mx-auto w-full max-w-7xl flex-1 px-4 py-6">
          <Outlet />
        </main>
        <footer className="border-t border-slate-200 py-6 text-center text-xs text-muted">
          Marketplace · buy and sell near you ·{' '}
          <Link to="/privacy" className="hover:text-ink hover:underline">
            Privacy
          </Link>
        </footer>
      </div>
    </ChatProvider>
  );
}
