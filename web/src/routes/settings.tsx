import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { ApiError, errorMessage } from '@/api/fetcher';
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
  const profile = useGetMyProfile();
  if (profile.isPending) return <PageSpinner />;
  if (!profile.data) return <ErrorBox>Could not load your profile.</ErrorBox>;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <h1 className="text-2xl font-semibold">Settings</h1>
      <AvatarCard userName={profile.data.userName} avatarUrl={profile.data.avatarUrl} />
      <ProfileCard profile={profile.data} />
      <PasswordCard />
      <SessionsCard />
    </div>
  );
}

function AvatarCard({ userName, avatarUrl }: { userName: string; avatarUrl?: string | null }) {
  const queryClient = useQueryClient();
  const upload = useUploadAvatar();
  const remove = useDeleteAvatar();
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: getGetMyProfileQueryKey() }),
      queryClient.invalidateQueries({ queryKey: currentUserQuery.queryKey }),
    ]);

  return (
    <Card className="flex items-center gap-6">
      <Avatar url={avatarUrl} name={userName} size={80} />
      <div className="space-y-2">
        <h2 className="font-semibold">Profile picture</h2>
        <div className="flex gap-2">
          <label className="inline-flex cursor-pointer items-center rounded-lg bg-white px-3 py-1.5 text-sm font-medium shadow-sm ring-1 ring-slate-200 hover:bg-slate-50">
            {upload.isPending ? 'Uploading…' : 'Upload new'}
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="sr-only"
              onChange={async (e) => {
                const file = e.target.files?.[0];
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
              Remove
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
      setErrors(err instanceof ApiError ? err.fieldErrors : { description: errorMessage(err) });
    }
  }

  return (
    <Card>
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">About you</h2>
        <Field
          label="Description"
          error={errors.description}
          hint={`${form.description.length}/250`}
        >
          <Textarea
            value={form.description}
            maxLength={250}
            onChange={(e) => setForm({ ...form, description: e.target.value })}
          />
        </Field>
        <Field label="Phone number" error={errors.phoneNumber} hint="8–15 digits, no spaces.">
          <Input
            inputMode="tel"
            value={form.phoneNumber}
            onChange={(e) => setForm({ ...form, phoneNumber: e.target.value.replace(/\s/g, '') })}
          />
        </Field>
        <div className="space-y-2 rounded-lg bg-slate-50 p-4 text-sm">
          <p className="font-medium">Who can see your contact details</p>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              className="accent-brand-600"
              checked={form.showPhone}
              onChange={(e) => setForm({ ...form, showPhone: e.target.checked })}
            />
            Show my phone number on my ads and profile
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              className="accent-brand-600"
              checked={form.showEmail}
              onChange={(e) => setForm({ ...form, showEmail: e.target.checked })}
            />
            Show my email ({profile.email})
          </label>
          <p className="text-xs text-muted">
            Visitors who are not signed in only see a masked version (•••••123).
          </p>
        </div>
        {saved && <Notice>Saved.</Notice>}
        <div className="flex justify-end">
          <Button type="submit" loading={update.isPending}>
            Save profile
          </Button>
        </div>
      </form>
    </Card>
  );
}

function PasswordCard() {
  const change = useChangePassword();
  const [form, setForm] = useState({ currentPassword: '', newPassword: '' });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [done, setDone] = useState(false);

  useEffect(() => setDone(false), [form]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    try {
      await change.mutateAsync({ data: form });
      setForm({ currentPassword: '', newPassword: '' });
      setDone(true);
    } catch (err) {
      setErrors(err instanceof ApiError ? err.fieldErrors : { newPassword: errorMessage(err) });
    }
  }

  return (
    <Card>
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">Change password</h2>
        <Field label="Current password" error={errors.currentPassword}>
          <Input
            type="password"
            autoComplete="current-password"
            value={form.currentPassword}
            onChange={(e) => setForm({ ...form, currentPassword: e.target.value })}
          />
        </Field>
        <Field label="New password" error={errors.newPassword}>
          <Input
            type="password"
            autoComplete="new-password"
            value={form.newPassword}
            onChange={(e) => setForm({ ...form, newPassword: e.target.value })}
          />
        </Field>
        {done && <Notice>Password changed. Other devices were signed out.</Notice>}
        <div className="flex justify-end">
          <Button
            type="submit"
            loading={change.isPending}
            disabled={!form.currentPassword || !form.newPassword}
          >
            Change password
          </Button>
        </div>
      </form>
    </Card>
  );
}

function SessionsCard() {
  const logoutEverywhere = useLogoutEverywhere();
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  return (
    <Card className="flex flex-wrap items-center justify-between gap-4">
      <div>
        <h2 className="font-semibold">Sign out everywhere</h2>
        <p className="text-sm text-muted">
          Ends every session on every device, including this one.
        </p>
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
        Sign out everywhere
      </Button>
    </Card>
  );
}
