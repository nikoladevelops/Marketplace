import { Link, createFileRoute } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useForgotPassword } from '@/api/generated/endpoints/auth/auth';
import { Button, Card, ErrorBox, Field, Input, Notice } from '@/components/ui';
import { solveChallenge } from '@/lib/challenge';
import { formErrors } from '@/lib/forms';
import { requireGuest } from '@/lib/guards';
import { limits } from '@/lib/limits';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/forgot-password')({
  beforeLoad: ({ context }) => requireGuest(context.queryClient),
  component: ForgotPassword,
});

// Asks for a reset link. The API answers the same whether the email has an account or not, so the
// page always says "if an account uses it, a link is on its way".
function ForgotPassword() {
  const { t } = useTranslation();
  usePageTitle(t('forgot.title'));
  const forgot = useForgotPassword();
  const [email, setEmail] = useState('');
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    setBusy(true);
    const address = email.trim();
    try {
      // The security check keeps bots from sending emails through the site.
      await forgot.mutateAsync({ data: { email: address, proof: await solveChallenge() } });
      setSentTo(address);
    } catch (err) {
      setErrors(formErrors(err, 'form', ['email']));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-md py-4 sm:py-10">
      <Card className="space-y-6 p-6 sm:p-8">
        <div>
          <h1 className="text-2xl font-semibold">{t('forgot.title')}</h1>
          <p className="mt-1 text-sm text-muted">{t('forgot.subtitle')}</p>
        </div>
        {sentTo ? (
          <Notice>{t('forgot.sent', { email: sentTo })}</Notice>
        ) : (
          <form onSubmit={submit} className="space-y-4">
            <Field label={t('forgot.email')} error={errors.email}>
              <Input
                type="email"
                autoComplete="email"
                value={email}
                maxLength={limits.email}
                onChange={(e) => setEmail(e.target.value)}
                required
                autoFocus
              />
            </Field>
            {errors.form && <ErrorBox>{errors.form}</ErrorBox>}
            <Button type="submit" loading={busy} className="w-full">
              {t('forgot.submit')}
            </Button>
          </form>
        )}
        <p className="text-center text-sm">
          <Link
            to="/login"
            search={{ redirect: undefined }}
            className="inline-block py-1 font-medium text-accent hover:underline"
          >
            {t('forgot.back')}
          </Link>
        </p>
      </Card>
    </div>
  );
}
