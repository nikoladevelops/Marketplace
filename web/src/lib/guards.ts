import type { QueryClient } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import { currentUserQuery } from './auth';

// The signed-in user for a route's beforeLoad. A suspended account counts as none: the query cache's
// error handler (main.tsx) is already on its way to the "suspended" page.
export const signedInUser = (queryClient: QueryClient) =>
  queryClient.ensureQueryData(currentUserQuery).catch(() => null);

// Used in a route's beforeLoad: visitors are sent to /login and come back afterwards.
// This is only for a nicer UX: the API enforces every permission on its own.
export async function requireUser(queryClient: QueryClient, href: string) {
  const user = await signedInUser(queryClient);
  if (!user) throw redirect({ to: '/login', search: { redirect: href } });
  return user;
}

export async function requireAdmin(queryClient: QueryClient, href: string) {
  const user = await requireUser(queryClient, href);
  if (!user.roles.includes('Admin')) throw redirect({ to: '/' });
  return user;
}

// For the sign-in and register pages: someone already signed in goes on to where they wanted to be
// (registering a second account would silently replace the current session).
export async function requireGuest(queryClient: QueryClient, target?: string) {
  const user = await signedInUser(queryClient);
  if (user) throw redirect({ to: safeRedirect(target) });
}

// Only allow redirects inside this site ("/ads/5"), never to another domain ("//evil.com").
// Browsers read a backslash like a slash, so "/\evil.com" is "//evil.com" too, and they drop tabs and
// line breaks from addresses, so "/<tab>/evil.com" is as well: any space or control character is refused.
export const safeRedirect = (target: string | undefined) =>
  target && target.startsWith('/') && !target.startsWith('//') && !/[\\\s\p{Cc}]/u.test(target)
    ? target
    : '/';
