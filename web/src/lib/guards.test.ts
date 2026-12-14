import { describe, expect, it } from 'vite-plus/test';
import { QueryClient } from '@tanstack/react-query';
import { ApiError } from '@/api/fetcher';
import { currentUserQuery } from './auth';
import { requireGuest, requireUser, safeRedirect, signedInUser } from './guards';

// After login we jump to ?redirect=..., which anyone can put in a link.
// Only same-site paths may pass, or a phishing link could bounce users to another domain.
describe('safeRedirect', () => {
  it.each(['/ads/5', '/messages/3/bob?x=1', '/'])('keeps the local path %s', (path) => {
    expect(safeRedirect(path)).toBe(path);
  });

  // Browsers drop tabs and line breaks from an address: "/<tab>/evil.com" becomes "//evil.com".
  it.each(['/\t/evil.com', '/\n/evil.com', '/\r/evil.com', '/ /evil.com', '/\x00/evil.com'])(
    'refuses %j, which a browser reads as another domain',
    (path) => {
      expect(safeRedirect(path)).toBe('/');
    },
  );

  it.each([
    '//evil.example',
    '/\\evil.example',
    '/\\/evil.example',
    'https://evil.example',
    'javascript:alert(1)',
    'ads/5',
    '',
    undefined,
  ])('falls back to / for %s', (target) => {
    expect(safeRedirect(target)).toBe('/');
  });
});

// Route guards read the signed-in user. A suspended account makes that request fail; the guards must
// then treat the visitor as signed out (the app is already on its way to the "suspended" page) instead
// of throwing, which showed the error page for a moment.
describe('route guards', () => {
  it('treat a failed user request as signed out', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    queryClient.setQueryDefaults(currentUserQuery.queryKey, {
      queryFn: () =>
        Promise.reject(
          new ApiError(403, { detail: 'Suspended.', code: 'account_banned' } as never),
        ),
    });
    expect(await signedInUser(queryClient)).toBeNull();
  });

  it('send visitors to sign in and back', async () => {
    const queryClient = new QueryClient();
    queryClient.setQueryData(currentUserQuery.queryKey, null);
    await expect(requireUser(queryClient, '/saved')).rejects.toMatchObject({
      options: { to: '/login', search: { redirect: '/saved' } },
    });
  });

  it('keep signed-in users away from the sign-in page', async () => {
    const queryClient = new QueryClient();
    queryClient.setQueryData(currentUserQuery.queryKey, { userName: 'anna', roles: [] } as never);
    await expect(requireGuest(queryClient, '/ads/5')).rejects.toMatchObject({
      options: { to: '/ads/5' },
    });
  });
});
