import { useQueryClient } from '@tanstack/react-query';
import { formErrors } from '@/lib/forms';
import { limits } from '@/lib/limits';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useLogoutEverywhere } from '@/api/generated/endpoints/auth/auth';
import {
  getGetMyProfileQueryKey,
  useChangePassword,
  useDeleteAvatar,
  useGetMyProfile,
  useUpdateMyProfile,
  useUploadAvatar,
} from '@/api/generated/endpoints/profiles/profiles';
import {
  Avatar,
  Button,
  Card,
  ErrorBox,
  Field,
  Input,
  Notice,
  PageSpinner,
  Textarea,
} from '@/components/ui';
import { currentUserQuery } from '@/lib/auth';
import { requireUser } from '@/lib/guards';

export const Route = createFileRoute('/settings')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Settings,
});

function Settings() {
  const { t } = useTranslation();
  const profile = useGetMyProfile();
  if (profile.isPending) return <PageSpinner />;
  if (!profile.data) return <ErrorBox>{t('settings.loadFailed')}</ErrorBox>;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <h1 className="text-2xl font-semibold">{t('settings.title')}</h1>
      <AvatarCard userName={profile.data.userName} avatarUrl={profile.data.avatarUrl} />
      <ProfileCard profile={profile.data} />
      <PasswordCard />
      <SessionsCard />
    </div>
  );
}

function AvatarCard({ userName, avatarUrl }: { userName: string; avatarUrl?: string | null }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const upload = useUploadAvatar();
  const remove = useDeleteAvatar();
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: getGetMyProfileQueryKey() }),
      queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey }),
    ]);

  return (
    <Card className="flex items-center gap-4 sm:gap-6">
      <Avatar url={avatarUrl} name={userName} size={80} />
      <div className="space-y-2">
        <h2 className="font-semibold">{t('settings.picture')}</h2>
        <div className="flex flex-wrap gap-2">
          <label className="inline-flex cursor-pointer items-center rounded-lg bg-white px-3 py-1.5 text-sm font-medium shadow-sm ring-1 ring-slate-200 hover:bg-slate-50">
            {upload.isPending ? t('settings.uploading') : t('settings.upload')}
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="sr-only"
              disabled={upload.isPending}
              onChange={async (e) => {
                const file = e.target.files?.[0];
                // Cleared at once, so choosing the same photo again (after removing it) uploads it again.
                e.target.value = '';
                if (file) {
                  await upload.mutateAsync({ data: { file } }).catch(() => undefined);
                  await refresh();
                }
              }}
            />
          </label>
          {avatarUrl && (
            <Button
              variant="ghost"
              size="sm"
              onClick={async () => (await remove.mutateAsync(), await refresh())}
            >
              {t('common.remove')}
            </Button>
          )}
        </div>
        {upload.error && <p className="text-sm text-red-600">{errorMessage(upload.error)}</p>}
      </div>
    </Card>
  );
}

function ProfileCard({
  profile,
}: {
  profile: {
    description?: string | null;
    phoneNumber?: string | null;
    showPhone: boolean;
    showEmail: boolean;
    email: string;
  };
}) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const update = useUpdateMyProfile();
  const [form, setForm] = useState({
    description: profile.description ?? '',
    phoneNumber: profile.phoneNumber ?? '',
    showPhone: profile.showPhone,
    showEmail: profile.showEmail,
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    setSaved(false);
    try {
      const updated = await update.mutateAsync({
        data: { ...form, phoneNumber: form.phoneNumber || null },
      });
      queryClient.setQueryData(getGetMyProfileQueryKey(), updated);
      setSaved(true);
    } catch (err) {
      setErrors(formErrors(err, 'description'));
    }
  }

  return (
    <Card>
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">{t('settings.about')}</h2>
        <Field
          label={t('settings.description')}
          error={errors.description}
          hint={`${form.description.length}/${limits.profileDescription}`}
        >
          <Textarea
            value={form.description}
            maxLength={limits.profileDescription}
            onChange={(e) => setForm({ ...form, description: e.target.value })}
          />
        </Field>
        <Field
          label={t('settings.phone')}
          error={errors.phoneNumber}
          hint={t('settings.phoneHint')}
        >
          <Input
            inputMode="tel"
            value={form.phoneNumber}
            onChange={(e) => setForm({ ...form, phoneNumber: e.target.value.replace(/\s/g, '') })}
          />
        </Field>
        <div className="space-y-2 rounded-lg bg-slate-50 p-4 text-sm">
          <p className="font-medium">{t('settings.whoSees')}</p>
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-1 accent-brand-600"
              checked={form.showPhone}
              onChange={(e) => setForm({ ...form, showPhone: e.target.checked })}
            />
            {t('settings.showPhone')}
          </label>
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-1 accent-brand-600"
              checked={form.showEmail}
              onChange={(e) => setForm({ ...form, showEmail: e.target.checked })}
            />
            <span className="min-w-0 break-words">
              {t('settings.showEmail', { email: profile.email })}
            </span>
          </label>
          <p className="text-xs text-muted">{t('settings.maskedHint')}</p>
        </div>
        {saved && <Notice>{t('common.saved')}</Notice>}
        <div className="flex justify-end">
          <Button type="submit" loading={update.isPending}>
            {t('settings.saveProfile')}
          </Button>
        </div>
      </form>
    </Card>
  );
}

function PasswordCard() {
  const { t } = useTranslation();
  const change = useChangePassword();
  const [form, setForm] = useState({ currentPassword: '', newPassword: '' });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [done, setDone] = useState(false);

  useEffect(() => {
    setDone(false);
  }, [form]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    try {
      await change.mutateAsync({ data: form });
      setForm({ currentPassword: '', newPassword: '' });
      setDone(true);
    } catch (err) {
      setErrors(formErrors(err, 'newPassword'));
    }
  }

  return (
    <Card>
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">{t('settings.passwordTitle')}</h2>
        <Field label={t('settings.currentPassword')} error={errors.currentPassword}>
          <Input
            type="password"
            autoComplete="current-password"
            value={form.currentPassword}
            maxLength={limits.password.max}
            onChange={(e) => setForm({ ...form, currentPassword: e.target.value })}
          />
        </Field>
        <Field label={t('settings.newPassword')} error={errors.newPassword}>
          <Input
            type="password"
            autoComplete="new-password"
            value={form.newPassword}
            minLength={limits.password.min}
            maxLength={limits.password.max}
            onChange={(e) => setForm({ ...form, newPassword: e.target.value })}
          />
        </Field>
        {done && <Notice>{t('settings.passwordChanged')}</Notice>}
        <div className="flex justify-end">
          <Button
            type="submit"
            loading={change.isPending}
            disabled={!form.currentPassword || !form.newPassword}
          >
            {t('settings.changePassword')}
          </Button>
        </div>
      </form>
    </Card>
  );
}

function SessionsCard() {
  const { t } = useTranslation();
  const logoutEverywhere = useLogoutEverywhere();
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  return (
    <Card className="flex flex-wrap items-center justify-between gap-4">
      <div>
        <h2 className="font-semibold">{t('settings.everywhereTitle')}</h2>
        <p className="text-sm text-muted">{t('settings.everywhereText')}</p>
      </div>
      <Button
        variant="danger"
        loading={logoutEverywhere.isPending}
        onClick={async () => {
          await logoutEverywhere.mutateAsync();
          queryClient.setQueryData(currentUserQuery.queryKey, null);
          await navigate({ to: '/login', search: { redirect: undefined } });
        }}
      >
        {t('settings.everywhere')}
      </Button>
    </Card>
  );
}
