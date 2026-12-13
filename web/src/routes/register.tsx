import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { ApiError, errorMessage } from '@/api/fetcher';
import { login, useRegister } from '@/api/generated/endpoints/auth/auth';
import { Button, Card, ErrorBox, Field, Input } from '@/components/ui';
import { currentUserQuery } from '@/lib/auth';
import { solveChallenge } from '@/lib/challenge';

export const Route = createFileRoute('/register')({ component: Register });

function Register() {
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
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    setError(null);

    if (form.password !== form.confirm)
      return setErrors({ confirm: 'The passwords do not match.' });
    if (!form.terms) return setError('Please confirm you have read the privacy notice.');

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
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0)
        setErrors(err.fieldErrors);
      else setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  const set = (key: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setForm({ ...form, [key]: e.target.type === 'checkbox' ? e.target.checked : e.target.value });

  return (
    <div className="mx-auto max-w-md py-10">
      <Card className="space-y-6 p-8">
        <div>
          <h1 className="text-2xl font-semibold">Create your account</h1>
          <p className="mt-1 text-sm text-muted">Free, and you can list up to 20 ads.</p>
        </div>
        <form onSubmit={submit} className="space-y-4">
          <Field
            label="User name"
            error={errors.userName}
            hint="3–15 characters: letters, digits, _ - ."
          >
            <Input
              autoComplete="username"
              value={form.userName}
              onChange={set('userName')}
              required
              minLength={3}
              maxLength={15}
              autoFocus
            />
          </Field>
          <Field label="Email" error={errors.email} hint="Only shown to others if you choose so.">
            <Input
              type="email"
              autoComplete="email"
              value={form.email}
              onChange={set('email')}
              required
            />
          </Field>
          <Field
            label="Password"
            error={errors.password}
            hint="At least 8 characters with upper and lower case, a digit and a symbol."
          >
            <Input
              type="password"
              autoComplete="new-password"
              value={form.password}
              onChange={set('password')}
              required
              minLength={8}
            />
          </Field>
          <Field label="Confirm password" error={errors.confirm}>
            <Input
              type="password"
              autoComplete="new-password"
              value={form.confirm}
              onChange={set('confirm')}
              required
            />
          </Field>
          <label className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              checked={form.terms}
              onChange={set('terms')}
              className="accent-brand-600"
            />
            I have read the{' '}
            <Link to="/privacy" target="_blank" className="text-brand-700 hover:underline">
              privacy notice
            </Link>
            .
          </label>
          {error && <ErrorBox>{error}</ErrorBox>}
          <Button type="submit" loading={busy} className="w-full">
            Create account
          </Button>
        </form>
        <p className="text-center text-sm text-muted">
          Already registered?{' '}
          <Link
            to="/login"
            search={{ redirect: undefined }}
            className="font-medium text-brand-700 hover:underline"
          >
            Sign in
          </Link>
        </p>
      </Card>
    </div>
  );
}
