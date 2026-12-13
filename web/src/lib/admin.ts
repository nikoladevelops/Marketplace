import { useQueryClient } from '@tanstack/react-query';

// Every admin action changes lists in the admin panel; refetching all admin queries keeps them in sync.
export function useRefreshAdmin() {
  const queryClient = useQueryClient();
  return () =>
    queryClient.invalidateQueries({
      predicate: (q) => String(q.queryKey[0]).startsWith('/api/admin'),
    });
}
