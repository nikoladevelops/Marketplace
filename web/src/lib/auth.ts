import { queryOptions, useQuery } from '@tanstack/react-query';
import { ApiError } from '@/api/fetcher';
import { getCurrentUser } from '@/api/generated/endpoints/auth/auth';
import type { CurrentUserResponse } from '@/api/generated/model';

// The signed-in user, or null for visitors. Every component that needs it shares this one query.
export const currentUserQuery = queryOptions({
  queryKey: ['auth', 'me'] as const,
  queryFn: async (): Promise<CurrentUserResponse | null> => {
    try {
      return await getCurrentUser();
    } catch (error) {
      if (error instanceof ApiError && (error.status === 401 || error.status === 403)) return null;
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
