import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, errorMessage } from '@/api/fetcher';
import { useLogin } from '@/api/generated/endpoints/auth/auth';
import type { ProofOfWork } from '@/api/generated/model';
import { Button, Card, ErrorBox, Field, Input } from '@/components/ui';
import { currentUserQuery } from '@/lib/auth';
import { solveChallenge } from '@/lib/challenge';
import { safeRedirect } from '@/lib/guards';

export const Route = createFileRoute('/login')({
  validateSearch: (s: Record<string, unknown>) => ({
    redirect: typeof s.redirect === 'string' ? s.redirect : undefined,
  }),
  component: Login,
});

function Login() {
  const { t } = useTranslation();
  const { redirect } = Route.useSearch();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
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
      await queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey });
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
        <form onSubmit={submit} className="space-y-4">
          <Field label={t('login.login')}>
            <Input
              autoComplete="username"
              value={form.login}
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
              onChange={(e) => setForm({ ...form, password: e.target.value })}
              required
            />
          </Field>
          <label className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              checked={form.rememberMe}
              onChange={(e) => setForm({ ...form, rememberMe: e.target.checked })}
              className="accent-brand-600"
            />
            {t('login.remember')}
          </label>
          {error && <ErrorBox>{error}</ErrorBox>}
          <Button type="submit" loading={busy} className="w-full">
            {t('login.submit')}
          </Button>
        </form>
        <p className="text-center text-sm text-muted">
          {t('login.newHere')}{' '}
          <Link to="/register" className="font-medium text-brand-700 hover:underline">
            {t('login.createAccount')}
          </Link>
        </p>
      </Card>
    </div>
  );
}
