import { Link, createFileRoute, redirect } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { Card } from '@/components/ui';
import { signedInUser } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

// Shown after the API said "account suspended" (see endSuspendedSession, which already signed out).
// Someone who is signed in and opens this address by hand has nothing to see here.
export const Route = createFileRoute('/suspended')({
  beforeLoad: async ({ context }) => {
    if (await signedInUser(context.queryClient)) throw redirect({ to: '/' });
  },
  component: Suspended,
});

function Suspended() {
  const { t } = useTranslation();
  usePageTitle(t('suspended.title'));

  return (
    <div className="mx-auto max-w-lg py-10 sm:py-16">
      <Card className="space-y-3 p-6 text-center sm:p-8">
        <h1 className="text-2xl font-semibold">{t('suspended.title')}</h1>
        <p className="text-muted">{t('suspended.text')}</p>
        <Link to="/" className="inline-block pt-2 font-medium text-accent hover:underline">
          {t('common.backHome')}
        </Link>
      </Card>
    </div>
  );
}
