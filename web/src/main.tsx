import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  RouterProvider,
  createRouter,
  parseSearchWith,
  stringifySearchWith,
} from '@tanstack/react-router';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@fontsource-variable/inter';
import { ApiError } from './api/fetcher';
import { PageError } from './components/PageError';
import { i18n } from './i18n';
import { currentUserQuery, endSuspendedSession } from './lib/auth';
import { reloadOnStaleVersion } from './lib/staleVersion';
import { routeTree } from './routeTree.gen';
import './styles.css';

// When any request says the session is over (ban, password change elsewhere, expiry),
// forget the user so the UI switches to "signed out" everywhere at once.
function onApiError(error: unknown) {
  if (!(error instanceof ApiError)) return;
  if (error.code === 'account_banned') {
    void endSuspendedSession(queryClient);
    void router.navigate({ to: '/suspended' });
  } else if (error.status === 401 && queryClient.getQueryData(currentUserQuery.queryKey)) {
    void queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
  }
}

const queryClient = new QueryClient({
  queryCache: new QueryCache({ onError: onApiError }),
  mutationCache: new MutationCache({ onError: onApiError }),
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      // Retrying 4xx answers is pointless (not found / forbidden will not change).
      retry: (failures, error) =>
        !(error instanceof ApiError && error.status < 500) && failures < 3,
    },
  },
});

// The API answers in the chosen language (error texts, chat notices): reload what is on screen.
i18n.on('languageChanged', () => void queryClient.invalidateQueries());

reloadOnStaleVersion();

const router = createRouter({
  routeTree,
  context: { queryClient },
  defaultPreload: 'intent',
  // Plain query strings (?q=3500&page=2) instead of the router's JSON values (?q=%223500%22): the
  // links people share stay readable. Numbers and true/false still arrive typed; each route's
  // validateSearch (lib/search.ts) turns them into what it needs.
  parseSearch: parseSearchWith((value) => value),
  stringifySearch: stringifySearchWith(JSON.stringify),
  scrollRestoration: true,
  defaultErrorComponent: PageError,
});

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router;
  }
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
);
