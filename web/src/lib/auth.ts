import { queryOptions, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { ApiError } from '@/api/fetcher';
import { getCurrentUser, logout } from '@/api/generated/endpoints/auth/auth';
import type { CurrentUserResponse } from '@/api/generated/model';
import { useRecentlyViewed } from './recentlyViewed';

// The signed-in user, or null for visitors. Every component that needs it shares this one query.
export const currentUserQuery = queryOptions({
  queryKey: ['auth', 'me'] as const,
  queryFn: async (): Promise<CurrentUserResponse | null> => {
    try {
      return await getCurrentUser();
    } catch (error) {
      // Signed out or the session ended: a visitor. A suspension is not swallowed here: the query
      // cache's error handler (main.tsx) ends the session and shows the "suspended" page.
      if (error instanceof ApiError && error.status === 401) return null;
      throw error;
    }
  },
  staleTime: 5 * 60 * 1000,
});

export function useCurrentUser() {
  const { data, isPending } = useQuery(currentUserQuery);
  const user = data ?? null;
  return {
    user,
    isPending,
    isAdmin: user?.roles.includes('Admin') ?? false,
    isPremium: user?.roles.includes('Premium') ?? false,
  };
}

// Everything loaded for one account (chats, profile, admin lists) is dropped when the account changes,
// so nothing of it shows for the next person at this computer.
const forgetAccountData = (queryClient: QueryClient) =>
  queryClient.removeQueries({
    predicate: (query) => query.queryKey[0] !== currentUserQuery.queryKey[0],
  });

// After signing out or a suspension: the app shows the visitor view at once.
// "Recently viewed" goes too: it shows what the previous person looked at.
export function forgetUser(queryClient: QueryClient) {
  queryClient.setQueryData(currentUserQuery.queryKey, null);
  forgetAccountData(queryClient);
  useRecentlyViewed.getState().clear();
}

// The account was suspended (an API answer or the chat said so). Its cookie is useless now: the API
// answers "suspended" to every request, even the ad list, so it is removed right here. (The /suspended
// page used to do it, which signed out anyone who simply opened that address.)
export function endSuspendedSession(queryClient: QueryClient) {
  forgetUser(queryClient);
  return logout().catch(() => undefined);
}

export function useForgetUser() {
  const queryClient = useQueryClient();
  return () => forgetUser(queryClient);
}

// After signing in: loads the new user. Data cached for an earlier account (one whose session simply
// expired, for example) is dropped first.
export function useSignedIn() {
  const queryClient = useQueryClient();
  return async () => {
    forgetAccountData(queryClient);
    await queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
  };
}
