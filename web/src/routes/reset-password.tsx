import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useResetPassword } from '@/api/generated/endpoints/auth/auth';
import { Button, Card, ErrorBox, Field, Input } from '@/components/ui';
import { useForgetUser } from '@/lib/auth';
import { formErrors } from '@/lib/forms';
import { limits } from '@/lib/limits';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/reset-password')({
  validateSearch: (s: Record<string, unknown>) => ({
    email: typeof s.email === 'string' ? s.email : '',
    token: typeof s.token === 'string' ? s.token : '',
  }),
  component: ResetPassword,
});

// Opened from the link in the reset email: /reset-password?email=...&token=...
// Not only for visitors: someone signed in on this device may still have forgotten the password.
function ResetPassword() {
  const { t } = useTranslation();
  usePageTitle(t('reset.title'));
  const { email, token } = Route.useSearch();
  const navigate = useNavigate();
  const reset = useResetPassword();
  const forgetUser = useForgetUser();
  const [form, setForm] = useState({ password: '', repeat: '' });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    if (form.password !== form.repeat) return setErrors({ repeat: t('register.mismatch') });

    setBusy(true);
    try {
      await reset.mutateAsync({ data: { email, token, newPassword: form.password } });
      // Every session of the account has ended, this one too: sign in with the new password.
      // Forgotten here first: a user still cached as signed in would make the sign-in page send
      // them on to the home page, still looking signed in.
      forgetUser();
      await navigate({ to: '/login', search: { redirect: undefined, changed: true } });
    } catch (err) {
      setErrors(formErrors(err, 'token', ['newPassword']));
    } finally {
      setBusy(false);
    }
  }

  const askAgain = (
    <Link to="/forgot-password" className="mt-2 inline-block py-1 font-medium underline">
      {t('reset.askAgain')}
    </Link>
  );

  return (
    <div className="mx-auto max-w-md py-4 sm:py-10">
      <Card className="space-y-6 p-6 sm:p-8">
        <div>
          <h1 className="text-2xl font-semibold">{t('reset.title')}</h1>
          {email && (
            <p className="mt-1 text-sm break-words text-muted">{t('reset.subtitle', { email })}</p>
          )}
        </div>
        {!email || !token ? (
          <ErrorBox>
            {t('reset.brokenLink')}
            <br />
            {askAgain}
          </ErrorBox>
        ) : (
          <form onSubmit={submit} className="space-y-4">
            {/* Lets password managers save the new password for the right account. */}
            <input type="hidden" autoComplete="username" value={email} readOnly />
            <Field
              label={t('reset.newPassword')}
              error={errors.newPassword}
              hint={t('register.passwordHint')}
            >
              <Input
                type="password"
                autoComplete="new-password"
                value={form.password}
                onChange={(e) => setForm({ ...form, password: e.target.value })}
                required
                minLength={limits.password.min}
                maxLength={limits.password.max}
                autoFocus
              />
            </Field>
            <Field label={t('reset.repeat')} error={errors.repeat}>
              <Input
                type="password"
                autoComplete="new-password"
                value={form.repeat}
                onChange={(e) => setForm({ ...form, repeat: e.target.value })}
                required
                maxLength={limits.password.max}
              />
            </Field>
            {errors.token && (
              <ErrorBox>
                {errors.token}
                <br />
                {askAgain}
              </ErrorBox>
            )}
            <Button type="submit" loading={busy} className="w-full">
              {t('reset.submit')}
            </Button>
          </form>
        )}
      </Card>
    </div>
  );
}
