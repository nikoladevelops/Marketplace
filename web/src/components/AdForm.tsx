import { useState, type FormEvent } from 'react';
import { formErrors } from '@/lib/forms';
import { limits } from '@/lib/limits';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useGenerateListingDraft } from '@/api/generated/endpoints/ai/ai';
import { useUploadImage } from '@/api/generated/endpoints/uploads/uploads';
import type { AdWriteRequest } from '@/api/generated/model';
import { useCategories } from '@/lib/categories';
import { LocationPicker } from './Map';
import { Button, Card, ErrorBox, Field, Input, Notice, Select, Spinner, Textarea, cn } from './ui';

const MAX_BYTES = 5 * 1024 * 1024;

// An uploaded picture. `file` is kept for new uploads so the AI can look at them.
type FormImage = { id: string; url: string; file?: File };

export type AdFormValues = {
  title: string;
  description: string;
  price: string;
  location: string;
  categoryId: string;
  coords: { lat: number; lng: number } | null;
  images: FormImage[];
};

export const emptyAdForm: AdFormValues = {
  title: '',
  description: '',
  price: '',
  location: '',
  categoryId: '',
  coords: null,
  images: [],
};

// Shared by "Create ad" and "Edit ad". Pictures are uploaded as soon as they are picked
// (POST /api/uploads/images); the ad itself only sends their ids.
export function AdForm({
  initial,
  submitLabel,
  onSubmit,
}: {
  initial: AdFormValues;
  submitLabel: string;
  onSubmit: (request: AdWriteRequest) => Promise<void>;
}) {
  const { t } = useTranslation();
  const [values, setValues] = useState(initial);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [showMap, setShowMap] = useState(initial.coords !== null);
  const [aiNotice, setAiNotice] = useState<string | null>(null);

  const categories = useCategories();
  const upload = useUploadImage();
  const ai = useGenerateListingDraft();

  const set = <K extends keyof AdFormValues>(key: K, value: AdFormValues[K]) =>
    setValues((v) => ({ ...v, [key]: value }));

  async function addFiles(files: FileList | null) {
    if (!files) return;
    setFormError(null);
    for (const file of Array.from(files).slice(0, limits.adImages - values.images.length)) {
      if (file.size > MAX_BYTES) {
        setFormError(t('adForm.tooLarge', { name: file.name }));
        continue;
      }
      try {
        const uploaded = await upload.mutateAsync({ data: { file } });
        setValues((v) => ({
          ...v,
          images: [...v.images, { id: uploaded.id, url: uploaded.url, file }],
        }));
      } catch (error) {
        setFormError(`${file.name}: ${errorMessage(error)}`);
      }
    }
  }

  const removeImage = (id: string) =>
    set(
      'images',
      values.images.filter((i) => i.id !== id),
    );
  const makeMain = (id: string) =>
    set('images', [
      ...values.images.filter((i) => i.id === id),
      ...values.images.filter((i) => i.id !== id),
    ]);

  async function fillWithAi() {
    const files = values.images.map((i) => i.file).filter((f): f is File => f !== undefined);
    setAiNotice(null);
    try {
      const draft = await ai.mutateAsync({ data: { files } });
      setValues((v) => ({
        ...v,
        title: draft.title || v.title,
        description: draft.description || v.description,
        categoryId: draft.categoryId ? String(draft.categoryId) : v.categoryId,
      }));
      setAiNotice(t('adForm.aiFilled'));
    } catch (error) {
      setAiNotice(null);
      setFormError(errorMessage(error));
    }
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    setErrors({});
    setFormError(null);

    const price = Number(values.price);
    const local: Record<string, string> = {};
    if (values.images.length === 0) local.imageIds = t('adForm.needPhoto');
    if (!values.categoryId) local.categoryId = t('adForm.needCategory');
    if (!Number.isFinite(price) || price < 1) local.price = t('adForm.needPrice');
    if (Object.keys(local).length > 0) {
      setErrors(local);
      return;
    }

    setSubmitting(true);
    try {
      await onSubmit({
        title: values.title.trim(),
        description: values.description.trim(),
        price,
        location: values.location.trim(),
        categoryId: Number(values.categoryId),
        latitude: values.coords?.lat ?? null,
        longitude: values.coords?.lng ?? null,
        imageIds: values.images.map((i) => i.id),
      });
    } catch (error) {
      const { form, ...fields } = formErrors(error);
      setErrors(fields);
      setFormError(form ?? null);
    } finally {
      setSubmitting(false);
    }
  }

  const newFiles = values.images.some((i) => i.file);

  return (
    <form onSubmit={submit} className="space-y-6" noValidate>
      <Card className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h2 className="font-semibold">{t('adForm.photos')}</h2>
            <p className="text-sm text-muted">{t('adForm.photosHint')}</p>
          </div>
          <Button
            variant="secondary"
            size="sm"
            onClick={fillWithAi}
            loading={ai.isPending}
            disabled={!newFiles}
          >
            ✨ {t('adForm.fillWithAi')}
          </Button>
        </div>

        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {values.images.map((image, i) => (
            <div
              key={image.id}
              className="group relative aspect-square overflow-hidden rounded-xl bg-slate-100 ring-1 ring-slate-200"
            >
              <img src={image.url} alt="" className="size-full object-cover" />
              {i === 0 && (
                <span className="absolute top-2 left-2 rounded-md bg-brand-600 px-2 py-0.5 text-xs text-white">
                  {t('adForm.cover')}
                </span>
              )}
              {/* Shown on hover with a mouse; always shown on touch screens, which cannot hover. */}
              <div className="absolute inset-x-2 bottom-2 flex gap-1 transition pointer-fine:opacity-0 pointer-fine:group-focus-within:opacity-100 pointer-fine:group-hover:opacity-100">
                {i > 0 && (
                  <button
                    type="button"
                    onClick={() => makeMain(image.id)}
                    className="flex-1 rounded-md bg-white/90 px-2 py-1 text-xs shadow"
                  >
                    {t('adForm.makeCover')}
                  </button>
                )}
                <button
                  type="button"
                  onClick={() => removeImage(image.id)}
                  className="rounded-md bg-white/90 px-2 py-1 text-xs text-red-600 shadow"
                >
                  {t('common.remove')}
                </button>
              </div>
            </div>
          ))}

          {values.images.length < limits.adImages && (
            <label
              className={cn(
                'flex aspect-square cursor-pointer flex-col items-center justify-center gap-1 rounded-xl border-2 border-dashed text-sm text-muted transition hover:border-brand-500 hover:text-brand-700',
                errors.imageIds ? 'border-red-300' : 'border-slate-300',
              )}
            >
              {upload.isPending ? <Spinner /> : <span className="text-2xl">+</span>}
              <span>{t('adForm.addPhoto')}</span>
              <input
                type="file"
                accept="image/jpeg,image/png,image/webp"
                multiple
                className="sr-only"
                // One batch at a time: the free slots are counted when the batch starts.
                disabled={upload.isPending}
                onChange={(e) => {
                  void addFiles(e.target.files);
                  e.target.value = '';
                }}
              />
            </label>
          )}
        </div>
        {errors.imageIds && <p className="text-sm text-red-600">{errors.imageIds}</p>}
        {aiNotice && <Notice>{aiNotice}</Notice>}
        {!newFiles && values.images.length > 0 && (
          <p className="text-xs text-muted">{t('adForm.aiNeedsNewPhotos')}</p>
        )}
      </Card>

      <Card className="space-y-4">
        <Field
          label={t('adForm.title')}
          error={errors.title}
          hint={`${values.title.length}/${limits.adTitle}`}
        >
          <Input
            value={values.title}
            maxLength={limits.adTitle}
            required
            onChange={(e) => set('title', e.target.value)}
            placeholder={t('adForm.titlePlaceholder')}
          />
        </Field>
        <Field
          label={t('adForm.description')}
          error={errors.description}
          hint={t('adForm.descriptionHint', {
            length: values.description.length,
            ...limits.adDescription,
          })}
        >
          <Textarea
            value={values.description}
            maxLength={limits.adDescription.max}
            required
            onChange={(e) => set('description', e.target.value)}
            placeholder={t('adForm.descriptionPlaceholder')}
          />
        </Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label={t('adForm.price')} error={errors.price}>
            <Input
              type="number"
              inputMode="decimal"
              min={1}
              max={1000000}
              step="0.01"
              value={values.price}
              onChange={(e) => set('price', e.target.value)}
            />
          </Field>
          <Field label={t('adForm.category')} error={errors.categoryId}>
            <Select value={values.categoryId} onChange={(e) => set('categoryId', e.target.value)}>
              <option value="">{t('adForm.selectCategory')}</option>
              {categories.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </Select>
          </Field>
        </div>
      </Card>

      <Card className="space-y-4">
        <Field label={t('adForm.location')} error={errors.location} hint={t('adForm.locationHint')}>
          <Input
            value={values.location}
            maxLength={limits.adLocation}
            onChange={(e) => set('location', e.target.value)}
            placeholder={t('adForm.locationPlaceholder')}
          />
        </Field>
        <div className="flex flex-wrap items-center gap-3">
          <Button variant="secondary" size="sm" onClick={() => setShowMap(!showMap)}>
            {showMap ? t('adForm.hideMap') : `📍 ${t('adForm.pinOnMap')}`}
          </Button>
          {values.coords && (
            <>
              <span className="text-sm text-muted">
                {values.coords.lat}, {values.coords.lng}
              </span>
              <Button variant="ghost" size="sm" onClick={() => set('coords', null)}>
                {t('adForm.clearPin')}
              </Button>
            </>
          )}
        </div>
        {showMap && <LocationPicker value={values.coords} onChange={(c) => set('coords', c)} />}
      </Card>

      {formError && <ErrorBox>{formError}</ErrorBox>}

      <div className="flex justify-end">
        <Button
          type="submit"
          loading={submitting}
          // A photo that is still uploading would be missing from the ad.
          disabled={upload.isPending || ai.isPending}
          className="w-full px-8 sm:w-auto"
        >
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}
