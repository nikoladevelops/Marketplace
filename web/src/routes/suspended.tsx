import { Link, createFileRoute } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { Card } from '@/components/ui';

export const Route = createFileRoute('/suspended')({ component: Suspended });

function Suspended() {
  const { t } = useTranslation();
  return (
    <div className="mx-auto max-w-lg py-10 sm:py-16">
      <Card className="space-y-3 p-6 text-center sm:p-8">
        <h1 className="text-2xl font-semibold">{t('suspended.title')}</h1>
        <p className="text-muted">{t('suspended.text')}</p>
        <Link to="/" className="inline-block pt-2 font-medium text-brand-700 hover:underline">
          {t('common.backHome')}
        </Link>
      </Card>
    </div>
  );
}
