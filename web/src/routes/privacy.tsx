import { createFileRoute } from '@tanstack/react-router';
import { Trans, useTranslation } from 'react-i18next';
import { Card } from '@/components/ui';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/privacy')({ component: Privacy });

const sections = [
  ['privacy.visibleTitle', 'privacy.visible'],
  ['privacy.messagesTitle', 'privacy.messages'],
  ['privacy.aiTitle', 'privacy.ai'],
  ['privacy.browserTitle', 'privacy.browser'],
  ['privacy.deleteTitle', 'privacy.delete'],
] as const;

function Privacy() {
  const { t } = useTranslation();
  usePageTitle(t('privacy.title'));
  return (
    <div className="mx-auto max-w-2xl space-y-6 sm:py-6">
      <h1 className="text-2xl font-semibold">{t('privacy.title')}</h1>
      <Card className="space-y-5 leading-relaxed">
        {sections.map(([title, text]) => (
          <section key={title} className="space-y-1">
            <h2 className="font-semibold">{t(title)}</h2>
            <p className="text-sm sm:text-base">
              <Trans i18nKey={text} components={{ b: <strong /> }} />
            </p>
          </section>
        ))}
      </Card>
    </div>
  );
}
