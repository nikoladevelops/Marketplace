import type { QueryClient } from '@tanstack/react-query';
import { currentUserQuery } from './auth';

// After an ad was created, changed or deleted, every list that can show it is loaded again: the search,
// profiles, saved ads, "recently viewed" and recommendations, and the account's ad count ("3 of 20").
// Without this the lists kept their cached copy, and a new ad seemed to be missing.
const showsAds = (key: unknown) =>
  /^\/api\/(ads|users|me\/saved)/.test(String(key)) ||
  key === 'recommendations' ||
  key === currentUserQuery.queryKey[0];

export const refreshAdLists = (queryClient: QueryClient) =>
  queryClient.invalidateQueries({ predicate: (query) => showsAds(query.queryKey[0]) });
