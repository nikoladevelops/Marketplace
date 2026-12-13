import type { QueryClient } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import { currentUserQuery } from './auth';

// Used in a route's beforeLoad: visitors are sent to /login and come back afterwards.
// This is only for a nicer UX: the API enforces every permission on its own.
export async function requireUser(queryClient: QueryClient, href: string) {
  const user = await queryClient.ensureQueryData(currentUserQuery);
  if (!user) throw redirect({ to: '/login', search: { redirect: href } });
  return user;
}

export async function requireAdmin(queryClient: QueryClient, href: string) {
  const user = await requireUser(queryClient, href);
  if (!user.roles.includes('Admin')) throw redirect({ to: '/' });
  return user;
}

// Only allow redirects inside this site ("/ads/5"), never to another domain ("//evil.com").
export const safeRedirect = (target: string | undefined) =>
  target && target.startsWith('/') && !target.startsWith('//') ? target : '/';
