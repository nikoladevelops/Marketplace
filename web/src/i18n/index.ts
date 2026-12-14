import i18n from 'i18next';
import { initReactI18next, useTranslation } from 'react-i18next';
import { bg } from './bg';
import { en } from './en';
import { storage } from '@/lib/storage';

// The site speaks English (default) and Bulgarian. The choice is remembered in this browser, sent to
// the API as Accept-Language (so its error messages and AI listings match) and set on <html lang>.
export const languages = ['en', 'bg'] as const;
export type Language = (typeof languages)[number];

const storageKey = 'marketplace.language';

function savedLanguage(): Language {
  const saved = storage.get(storageKey);
  return languages.find((l) => l === saved) ?? 'en';
}

void i18n.use(initReactI18next).init({
  resources: { en: { translation: en }, bg: { translation: bg } },
  lng: savedLanguage(),
  fallbackLng: 'en',
  // React already escapes everything it renders.
  interpolation: { escapeValue: false },
});

const syncDocument = (language: string) => {
  if (typeof document !== 'undefined') document.documentElement.lang = language;
};
syncDocument(i18n.language);

export function setLanguage(language: Language) {
  storage.set(storageKey, language);
  syncDocument(language);
  return i18n.changeLanguage(language);
}

export const currentLanguage = () => i18n.language as Language;

// Category names come from the API in English; known ones are translated here, new ones stay English.
export function useCategoryName() {
  const { t } = useTranslation();
  return (name: string) => t(`categories.${name}`, { defaultValue: name });
}

export { i18n };
