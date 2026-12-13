import { useState } from 'react';
import type { AdImageResponse } from '@/api/generated/model';
import { cn } from './ui';

export function ImageGallery({ images, title }: { images: AdImageResponse[]; title: string }) {
  const [index, setIndex] = useState(0);
  const current = images[index];

  if (!current) {
    return (
      <div className="flex aspect-[4/3] items-center justify-center rounded-2xl bg-slate-100 text-muted">
        No photos
      </div>
    );
  }

  return (
    <div className="space-y-3">
      <div className="relative aspect-[4/3] overflow-hidden rounded-2xl bg-slate-900">
        <img src={current.url} alt={title} className="size-full object-contain" />
        {images.length > 1 && (
          <>
            <button
              onClick={() => setIndex((index - 1 + images.length) % images.length)}
              className="absolute top-1/2 left-3 -translate-y-1/2 rounded-full bg-white/80 px-3 py-2 shadow hover:bg-white"
              aria-label="Previous photo"
            >
              ‹
            </button>
            <button
              onClick={() => setIndex((index + 1) % images.length)}
              className="absolute top-1/2 right-3 -translate-y-1/2 rounded-full bg-white/80 px-3 py-2 shadow hover:bg-white"
              aria-label="Next photo"
            >
              ›
            </button>
          </>
        )}
      </div>
      {images.length > 1 && (
        <div className="flex gap-2">
          {images.map((image, i) => (
            <button
              key={image.id}
              onClick={() => setIndex(i)}
              className={cn(
                'size-16 overflow-hidden rounded-lg ring-2',
                i === index ? 'ring-brand-500' : 'ring-transparent opacity-70 hover:opacity-100',
              )}
            >
              <img src={image.url} alt="" className="size-full object-cover" />
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
