import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { AdImageResponse } from '@/api/generated/model';
import { Lightbox } from './Lightbox';
import { ArrowButton, cn } from './ui';

// The photos of an ad: one large photo, thumbnails below. Clicking the photo opens it full screen with zoom.
export function ImageGallery({ images, title }: { images: AdImageResponse[]; title: string }) {
  const { t } = useTranslation();
  const [chosen, setIndex] = useState(0);
  const [zoomed, setZoomed] = useState(false);
  // The ad can come back with fewer photos (edited in another tab): stay inside the list.
  const index = Math.min(chosen, Math.max(images.length - 1, 0));
  const current = images[index];

  if (!current) {
    return (
      <div className="flex aspect-[4/3] items-center justify-center rounded-2xl bg-fill text-muted">
        {t('gallery.noPhotos')}
      </div>
    );
  }

  const step = (by: number) => setIndex((index + by + images.length) % images.length);

  return (
    <div className="space-y-3">
      <div className="relative aspect-[4/3] overflow-hidden rounded-2xl bg-slate-900">
        <button
          onClick={() => setZoomed(true)}
          className="group size-full cursor-zoom-in"
          aria-label={t('gallery.open', { n: index + 1 })}
        >
          <img src={current.url} alt={title} className="size-full object-contain" />
          <span
            aria-hidden
            className="absolute right-3 bottom-3 rounded-full bg-black/50 px-2.5 py-1 text-sm text-white opacity-80 transition group-hover:opacity-100"
          >
            ⤢
          </span>
        </button>
        {images.length > 1 && (
          <>
            <ArrowButton side="left" label={t('gallery.previous')} onClick={() => step(-1)} />
            <ArrowButton side="right" label={t('gallery.next')} onClick={() => step(1)} />
          </>
        )}
      </div>

      {images.length > 1 && (
        <div className="flex gap-2 overflow-x-auto pb-1">
          {images.map((image, i) => (
            <button
              key={image.id}
              onClick={() => setIndex(i)}
              aria-label={t('gallery.photo', { n: i + 1 })}
              aria-current={i === index}
              className={cn(
                'size-16 shrink-0 overflow-hidden rounded-lg ring-2 sm:size-20',
                i === index ? 'ring-brand-500' : 'opacity-70 ring-transparent hover:opacity-100',
              )}
            >
              <img src={image.url} alt="" className="size-full object-cover" />
            </button>
          ))}
        </div>
      )}

      {zoomed && (
        <Lightbox
          images={images}
          index={index}
          title={title}
          onIndexChange={setIndex}
          onClose={() => setZoomed(false)}
        />
      )}
    </div>
  );
}
