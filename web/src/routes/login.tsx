import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage } from '@/api/fetcher';
import { useLogin } from '@/api/generated/endpoints/auth/auth';
import type { ProofOfWork } from '@/api/generated/model';
import { Button, Card, ErrorBox, Field, Input, Notice } from '@/components/ui';
import { useSignedIn } from '@/lib/auth';
import { solveChallenge } from '@/lib/challenge';
import { requireGuest, safeRedirect } from '@/lib/guards';
import { limits } from '@/lib/limits';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/login')({
  validateSearch: (s: Record<string, unknown>): { redirect?: string; changed?: true } => ({
    redirect: typeof s.redirect === 'string' ? s.redirect : undefined,
    // Set after a password reset: says why the user has to sign in again.
    changed: s.changed === true || s.changed === 'true' ? true : undefined,
  }),
  beforeLoad: ({ context, search }) => requireGuest(context.queryClient, search.redirect),
  component: Login,
});

function Login() {
  const { t } = useTranslation();
  usePageTitle(t('header.signIn'));
  const { redirect, changed } = Route.useSearch();
  const navigate = useNavigate();
  const signedIn = useSignedIn();
  const login = useLogin();
  const [form, setForm] = useState({ login: '', password: '', rememberMe: true });
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // useCookies: the API answers with an HttpOnly cookie instead of a token we would have to store.
  const signIn = (proof?: ProofOfWork) =>
    login.mutateAsync({ data: { ...form, proof }, params: { useCookies: true } });

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      try {
        await signIn();
      } catch (err) {
        // After a few wrong passwords the API wants a solved security check; solve it and retry once.
        if (!(err instanceof ApiError && err.code === 'challenge_required')) throw err;
        await signIn(await solveChallenge());
      }
      await signedIn();
      await navigate({ to: safeRedirect(redirect) });
    } catch (err) {
      setError(
        err instanceof ApiError && err.code === 'account_banned'
          ? t('login.suspended')
          : errorMessage(err),
      );
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-md py-4 sm:py-10">
      <Card className="space-y-6 p-6 sm:p-8">
        <div>
          <h1 className="text-2xl font-semibold">{t('login.title')}</h1>
          <p className="mt-1 text-sm text-muted">{t('login.subtitle')}</p>
        </div>
        {changed && <Notice>{t('login.passwordChanged')}</Notice>}
        <form onSubmit={submit} className="space-y-4">
          <Field label={t('login.login')}>
            <Input
              autoComplete="username"
              value={form.login}
              maxLength={limits.login}
              onChange={(e) => setForm({ ...form, login: e.target.value })}
              required
              autoFocus
            />
          </Field>
          <Field label={t('login.password')}>
            <Input
              type="password"
              autoComplete="current-password"
              value={form.password}
              maxLength={limits.password.max}
              onChange={(e) => setForm({ ...form, password: e.target.value })}
              required
            />
          </Field>
          <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
            <label className="flex items-center gap-2 py-1 text-sm">
              <input
                type="checkbox"
                checked={form.rememberMe}
                onChange={(e) => setForm({ ...form, rememberMe: e.target.checked })}
                className="accent-brand-600"
              />
              {t('login.remember')}
            </label>
            <Link to="/forgot-password" className="py-1 text-sm text-accent hover:underline">
              {t('login.forgot')}
            </Link>
          </div>
          {error && <ErrorBox>{error}</ErrorBox>}
          <Button type="submit" loading={busy} className="w-full">
            {t('login.submit')}
          </Button>
        </form>
        <p className="text-center text-sm text-muted">
          {t('login.newHere')}{' '}
          <Link to="/register" className="font-medium text-accent hover:underline">
            {t('login.createAccount')}
          </Link>
        </p>
      </Card>
    </div>
  );
}
