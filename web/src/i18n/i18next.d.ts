import 'i18next';
import type { en } from './en';

// Makes t('...') type-checked: a misspelt key is a compile error.
declare module 'i18next' {
  interface CustomTypeOptions {
    defaultNS: 'translation';
    resources: { translation: typeof en };
  }
}
