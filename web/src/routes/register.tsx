import { useQueryClient } from '@tanstack/react-query';
import { formErrors } from '@/lib/forms';
import { limits, userNamePattern } from '@/lib/limits';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { login, useRegister } from '@/api/generated/endpoints/auth/auth';
import { Button, Card, ErrorBox, Field, Input } from '@/components/ui';
import { currentUserQuery } from '@/lib/auth';
import { solveChallenge } from '@/lib/challenge';

export const Route = createFileRoute('/register')({ component: Register });

function Register() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const register = useRegister();
  const [form, setForm] = useState({
    userName: '',
    email: '',
    password: '',
    confirm: '',
    terms: false,
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});

    if (!userNamePattern.test(form.userName.trim()))
      return setErrors({ userName: t('register.userNameInvalid') });
    if (form.password !== form.confirm) return setErrors({ confirm: t('register.mismatch') });
    if (!form.terms) return setErrors({ form: t('register.needTerms') });

    setBusy(true);
    try {
      // A second of hashing in the browser keeps registration bots away (see lib/challenge.ts).
      const proof = await solveChallenge();
      await register.mutateAsync({
        data: { userName: form.userName, email: form.email, password: form.password, proof },
      });
      await login({ login: form.userName, password: form.password }, { useCookies: true });
      await queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
      await navigate({ to: '/' });
    } catch (err) {
      setErrors(formErrors(err));
    } finally {
      setBusy(false);
    }
  }

  const set = (key: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setForm({ ...form, [key]: e.target.type === 'checkbox' ? e.target.checked : e.target.value });

  return (
    <div className="mx-auto max-w-md py-4 sm:py-10">
      <Card className="space-y-6 p-6 sm:p-8">
        <div>
          <h1 className="text-2xl font-semibold">{t('register.title')}</h1>
          <p className="mt-1 text-sm text-muted">{t('register.subtitle')}</p>
        </div>
        <form onSubmit={submit} className="space-y-4">
          <Field
            label={t('register.userName')}
            error={errors.userName}
            hint={t('register.userNameHint')}
          >
            <Input
              autoComplete="username"
              value={form.userName}
              onChange={set('userName')}
              required
              minLength={limits.userName.min}
              maxLength={limits.userName.max}
              autoFocus
            />
          </Field>
          <Field label={t('register.email')} error={errors.email} hint={t('register.emailHint')}>
            <Input
              type="email"
              autoComplete="email"
              value={form.email}
              onChange={set('email')}
              required
              maxLength={limits.email}
            />
          </Field>
          <Field
            label={t('register.password')}
            error={errors.password}
            hint={t('register.passwordHint')}
          >
            <Input
              type="password"
              autoComplete="new-password"
              value={form.password}
              onChange={set('password')}
              required
              minLength={limits.password.min}
              maxLength={limits.password.max}
            />
          </Field>
          <Field label={t('register.confirm')} error={errors.confirm}>
            <Input
              type="password"
              autoComplete="new-password"
              value={form.confirm}
              onChange={set('confirm')}
              required
              maxLength={limits.password.max}
            />
          </Field>
          <label className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              checked={form.terms}
              onChange={set('terms')}
              className="accent-brand-600"
            />
            <span>
              <Trans
                i18nKey="register.terms"
                components={{
                  a: (
                    <Link
                      to="/privacy"
                      target="_blank"
                      className="text-brand-700 hover:underline"
                    />
                  ),
                }}
              />
            </span>
          </label>
          {errors.form && <ErrorBox>{errors.form}</ErrorBox>}
          <Button type="submit" loading={busy} className="w-full">
            {t('register.submit')}
          </Button>
        </form>
        <p className="text-center text-sm text-muted">
          {t('register.already')}{' '}
          <Link
            to="/login"
            search={{ redirect: undefined }}
            className="font-medium text-brand-700 hover:underline"
          >
            {t('register.signIn')}
          </Link>
        </p>
      </Card>
    </div>
  );
}
