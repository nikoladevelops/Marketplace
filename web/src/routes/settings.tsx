import { useQueryClient } from '@tanstack/react-query';
import { formErrors } from '@/lib/forms';
import { limits } from '@/lib/limits';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage, succeeded } from '@/api/fetcher';
import { useLogoutEverywhere } from '@/api/generated/endpoints/auth/auth';
import {
  getGetMyProfileQueryKey,
  useChangePassword,
  useDeleteAvatar,
  useDeleteMyAccount,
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
import { currentUserQuery, useCurrentUser, useForgetUser } from '@/lib/auth';
import { requireUser } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

export const Route = createFileRoute('/settings')({
  beforeLoad: ({ context, location }) => requireUser(context.queryClient, location.href),
  component: Settings,
});

function Settings() {
  const { t } = useTranslation();
  usePageTitle(t('settings.title'));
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
      <DeleteAccountCard />
    </div>
  );
}

function AvatarCard({ userName, avatarUrl }: { userName: string; avatarUrl?: string | null }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const upload = useUploadAvatar();
  const remove = useDeleteAvatar();
  const [tooLarge, setTooLarge] = useState<string | null>(null);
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
          <label className="inline-flex cursor-pointer items-center rounded-lg bg-card px-3 py-1.5 text-sm font-medium shadow-sm ring-1 ring-line hover:bg-subtle">
            {upload.isPending ? t('settings.uploading') : t('settings.upload')}
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="sr-only"
              disabled={upload.isPending}
              onChange={async (e) => {
                const file = e.target.files?.[0];
                // A message from an earlier attempt must not stay next to the new one.
                upload.reset();
                remove.reset();
                // Cleared at once, so choosing the same photo again (after removing it) uploads it again.
                e.target.value = '';
                setTooLarge(file && file.size > limits.photoBytes ? file.name : null);
                if (file && file.size <= limits.photoBytes) {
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
              loading={remove.isPending}
              onClick={async () => {
                upload.reset();
                setTooLarge(null);
                if (await succeeded(remove.mutateAsync())) await refresh();
              }}
            >
              {t('common.remove')}
            </Button>
          )}
        </div>
        {tooLarge ? (
          <p className="text-sm text-danger">{t('adForm.tooLarge', { name: tooLarge })}</p>
        ) : (
          !!(upload.error ?? remove.error) && (
            <p className="text-sm text-danger">{errorMessage(upload.error ?? remove.error)}</p>
          )
        )}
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
  // Any edit hides "Saved": it would be wrong for the new, unsaved values.
  const change = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    setSaved(false);
  };

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    setSaved(false);
    try {
      const updated = await update.mutateAsync({
        data: { ...form, phoneNumber: form.phoneNumber || null },
      });
      queryClient.setQueryData(getGetMyProfileQueryKey(), updated);
      // Show what was stored: the server trims, removes invisible characters and formats the phone.
      setForm((f) => ({
        ...f,
        description: updated.description ?? '',
        phoneNumber: updated.phoneNumber ?? '',
      }));
      setSaved(true);
    } catch (err) {
      setErrors(formErrors(err, 'description', ['description', 'phoneNumber']));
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
            onChange={(e) => change({ description: e.target.value })}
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
            maxLength={limits.phone}
            onChange={(e) => change({ phoneNumber: e.target.value.replace(/\s/g, '') })}
          />
        </Field>
        <div className="space-y-2 rounded-lg bg-subtle p-4 text-sm">
          <p className="font-medium">{t('settings.whoSees')}</p>
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-1 accent-brand-600"
              checked={form.showPhone}
              onChange={(e) => change({ showPhone: e.target.checked })}
            />
            {t('settings.showPhone')}
          </label>
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-1 accent-brand-600"
              checked={form.showEmail}
              onChange={(e) => change({ showEmail: e.target.checked })}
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
  const changePassword = useChangePassword();
  const [form, setForm] = useState({ currentPassword: '', newPassword: '', confirm: '' });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [done, setDone] = useState(false);
  // Typing hides "Password changed" (an effect on [form] would also hide it right after the success).
  const change = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    setDone(false);
  };

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    // There is no "forgot password" email: a typo in the new password would lock the account.
    if (form.newPassword !== form.confirm) return setErrors({ confirm: t('register.mismatch') });
    try {
      const { currentPassword, newPassword } = form;
      await changePassword.mutateAsync({ data: { currentPassword, newPassword } });
      setForm({ currentPassword: '', newPassword: '', confirm: '' });
      setDone(true);
    } catch (err) {
      setErrors(formErrors(err, 'newPassword', ['currentPassword', 'newPassword']));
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
            onChange={(e) => change({ currentPassword: e.target.value })}
          />
        </Field>
        <Field label={t('settings.newPassword')} error={errors.newPassword}>
          <Input
            type="password"
            autoComplete="new-password"
            value={form.newPassword}
            minLength={limits.password.min}
            maxLength={limits.password.max}
            onChange={(e) => change({ newPassword: e.target.value })}
          />
        </Field>
        <Field label={t('settings.repeatNewPassword')} error={errors.confirm}>
          <Input
            type="password"
            autoComplete="new-password"
            value={form.confirm}
            maxLength={limits.password.max}
            onChange={(e) => change({ confirm: e.target.value })}
          />
        </Field>
        {done && <Notice>{t('settings.passwordChanged')}</Notice>}
        <div className="flex justify-end">
          <Button
            type="submit"
            loading={changePassword.isPending}
            disabled={!form.currentPassword || !form.newPassword || !form.confirm}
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
  const forgetUser = useForgetUser();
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
          if (!(await succeeded(logoutEverywhere.mutateAsync()))) return;
          forgetUser();
          await navigate({ to: '/login', search: { redirect: undefined } });
        }}
      >
        {t('settings.everywhere')}
      </Button>
      {!!logoutEverywhere.error && <ErrorBox>{errorMessage(logoutEverywhere.error)}</ErrorBox>}
    </Card>
  );
}

function DeleteAccountCard() {
  const { t } = useTranslation();
  const { isAdmin } = useCurrentUser();
  const remove = useDeleteMyAccount();
  const forgetUser = useForgetUser();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    try {
      await remove.mutateAsync({ data: { password } });
      forgetUser();
      await navigate({ to: '/' });
    } catch (err) {
      setErrors(formErrors(err, 'form', ['password']));
    }
  }

  return (
    <Card className="space-y-3 ring-red-200">
      <h2 className="font-semibold text-danger">{t('settings.deleteTitle')}</h2>
      <p className="text-sm text-muted">{t('settings.deleteText')}</p>
      {isAdmin ? (
        <Notice>{t('settings.deleteAdmin')}</Notice>
      ) : open ? (
        <form onSubmit={submit} className="space-y-3">
          <Field label={t('settings.deleteConfirm')} error={errors.password}>
            <Input
              type="password"
              autoComplete="current-password"
              value={password}
              maxLength={limits.password.max}
              onChange={(e) => setPassword(e.target.value)}
              autoFocus
            />
          </Field>
          {errors.form && <ErrorBox>{errors.form}</ErrorBox>}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="ghost" onClick={() => setOpen(false)}>
              {t('common.cancel')}
            </Button>
            <Button type="submit" variant="danger" loading={remove.isPending} disabled={!password}>
              {t('settings.deleteButton')}
            </Button>
          </div>
        </form>
      ) : (
        <div className="flex justify-end">
          <Button variant="ghost" className="text-danger" onClick={() => setOpen(true)}>
            {t('settings.deleteStart')}
          </Button>
        </div>
      )}
    </Card>
  );
}
