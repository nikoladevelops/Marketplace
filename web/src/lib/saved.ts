import { useQueryClient } from '@tanstack/react-query';
import {
  getGetSavedAdIdsQueryKey,
  saveAd,
  unsaveAd,
  useGetSavedAdIds,
} from '@/api/generated/endpoints/saved/saved';
import { useCurrentUser } from './auth';

// The ♥ list of the signed-in user. Every heart on the page reads the same cached id list, and a
// click changes it at once (before the server answers), so the heart never feels slow. If the
// server says no, the list is loaded again and the heart shows the truth.
export function useSavedAds() {
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const ids = useGetSavedAdIds({ query: { enabled: !!user, staleTime: 5 * 60_000 } });
  const saved = new Set(ids.data ?? []);

  async function toggle(adId: number) {
    const key = getGetSavedAdIdsQueryKey();
    const wasSaved = saved.has(adId);
    queryClient.setQueryData(key, (old: number[] = []) =>
      wasSaved ? old.filter((id) => id !== adId) : [...old, adId],
    );
    try {
      await (wasSaved ? unsaveAd(adId) : saveAd(adId));
    } catch (error) {
      await queryClient.invalidateQueries({ queryKey: key });
      throw error;
    } finally {
      // The "Saved" page list (its key starts with the same path).
      void queryClient.invalidateQueries({ queryKey: ['/api/me/saved'] });
    }
  }

  return { isSaved: (adId: number) => saved.has(adId), toggle, signedIn: !!user };
}
