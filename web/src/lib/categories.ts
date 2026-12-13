import { useGetCategories } from '@/api/generated/endpoints/categories/categories';
import { currentLanguage, useCategoryName } from '@/i18n';

// The categories with names in the current language, in that language's alphabetical order.
export function useCategories() {
  const categories = useGetCategories();
  const categoryName = useCategoryName();
  const language = currentLanguage();

  return (categories.data ?? [])
    .map((c) => ({ id: c.id, name: categoryName(c.name) }))
    .sort((a, b) => a.name.localeCompare(b.name, language));
}
