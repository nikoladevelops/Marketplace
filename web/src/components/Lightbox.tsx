import { useCallback, useEffect, useRef, useState, type PointerEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { AdImageResponse } from '@/api/generated/model';
import { fit, maxScale, moveBy, zoomAt, type Point, type View } from '@/lib/zoom';
import { ArrowButton, cn } from './ui';

// Full-screen photo viewer with zoom, so buyers can inspect scratches, labels and details.
//   - mouse: wheel zooms where the pointer is, double-click toggles zoom, drag moves the photo
//   - touch: pinch zooms, double-tap toggles zoom, one finger moves a zoomed photo or swipes to the next one
//   - keyboard: ← → change photo, + - 0 zoom, Esc closes (native <dialog>)

const doubleClickScale = 2.5;
const swipeDistance = 60;
const darkArrow =
  'size-11 bg-white/15 text-2xl text-white shadow-none backdrop-blur hover:bg-white/25';

export function Lightbox({
  images,
  index,
  title,
  onIndexChange,
  onClose,
}: {
  images: AdImageResponse[];
  index: number;
  title: string;
  onIndexChange: (index: number) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const dialog = useRef<HTMLDialogElement>(null);
  const stage = useRef<HTMLDivElement>(null);
  const pointers = useRef(new Map<number, Point>());
  // start: where the first finger went down. pinched: a second finger joined, so it is no swipe.
  const gesture = useRef({
    start: { x: 0, y: 0 },
    pinchDistance: null as number | null,
    pinched: false,
  });
  const [view, setView] = useState<View>(fit);
  const [dragging, setDragging] = useState(false);
  const image = images[index];

  useEffect(() => {
    dialog.current?.showModal();
    // The page behind must not scroll while the viewer is open.
    const root = document.documentElement;
    root.style.overflow = 'hidden';
    return () => void (root.style.overflow = '');
  }, []);

  useEffect(() => {
    setView(fit);
  }, [index]);

  const go = useCallback(
    (step: number) => onIndexChange((index + step + images.length) % images.length),
    [index, images.length, onIndexChange],
  );

  // A point on the screen, relative to the middle of the stage (where the photo's centre sits).
  const fromCentre = (clientX: number, clientY: number): Point => {
    const r = stage.current!.getBoundingClientRect();
    return { x: clientX - (r.left + r.width / 2), y: clientY - (r.top + r.height / 2) };
  };

  const stageSize = () => stage.current!.getBoundingClientRect();

  const zoomBy = useCallback((factor: number, at: Point = { x: 0, y: 0 }) => {
    const size = stageSize();
    setView((v) => zoomAt(v, factor, at, size));
  }, []);

  // Wheel zoom must cancel the page scroll, which React's (passive) onWheel cannot do.
  useEffect(() => {
    const element = stage.current!;
    const onWheel = (e: WheelEvent) => {
      e.preventDefault();
      zoomBy(Math.exp(-e.deltaY * 0.002), fromCentre(e.clientX, e.clientY));
    };
    element.addEventListener('wheel', onWheel, { passive: false });
    return () => element.removeEventListener('wheel', onWheel);
  }, [zoomBy]);

  function onKeyDown(e: React.KeyboardEvent) {
    const actions: Record<string, () => void> = {
      ArrowLeft: () => go(-1),
      ArrowRight: () => go(1),
      '+': () => zoomBy(1.5),
      '=': () => zoomBy(1.5),
      '-': () => zoomBy(1 / 1.5),
      '0': () => setView(fit),
    };
    const action = actions[e.key];
    if (action) {
      e.preventDefault();
      action();
    }
  }

  const distance = () => {
    const [a, b] = [...pointers.current.values()];
    return Math.hypot(a!.x - b!.x, a!.y - b!.y);
  };

  function onPointerDown(e: PointerEvent) {
    // The arrow buttons sit on the stage: capturing their press made the click land on the stage,
    // so "next photo" did nothing with a mouse.
    if ((e.target as Element).closest('button')) return;
    e.currentTarget.setPointerCapture(e.pointerId);
    pointers.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pointers.current.size === 1) {
      gesture.current = {
        start: { x: e.clientX, y: e.clientY },
        pinchDistance: null,
        pinched: false,
      };
    } else if (pointers.current.size === 2) {
      gesture.current.pinchDistance = distance();
      gesture.current.pinched = true;
    }
    setDragging(true);
  }

  function onPointerMove(e: PointerEvent) {
    const previous = pointers.current.get(e.pointerId);
    if (!previous) return;
    pointers.current.set(e.pointerId, { x: e.clientX, y: e.clientY });

    if (pointers.current.size === 2 && gesture.current.pinchDistance) {
      const [a, b] = [...pointers.current.values()];
      const now = distance();
      zoomBy(now / gesture.current.pinchDistance, fromCentre((a!.x + b!.x) / 2, (a!.y + b!.y) / 2));
      gesture.current.pinchDistance = now;
    } else if (pointers.current.size === 1) {
      const size = stageSize();
      setView((v) => moveBy(v, e.clientX - previous.x, e.clientY - previous.y, size));
    }
  }

  function onPointerUp(e: PointerEvent) {
    // Only a press that started on the photo is a gesture (not one on an arrow button).
    if (!pointers.current.delete(e.pointerId)) return;
    if (pointers.current.size < 2) gesture.current.pinchDistance = null;
    if (pointers.current.size === 0) setDragging(false);

    // A sideways swipe on a photo that is not zoomed moves to the next one.
    const dx = e.clientX - gesture.current.start.x;
    const dy = e.clientY - gesture.current.start.y;
    if (
      pointers.current.size === 0 &&
      !gesture.current.pinched &&
      view.scale === 1 &&
      Math.abs(dx) > swipeDistance &&
      Math.abs(dx) > Math.abs(dy)
    ) {
      go(dx < 0 ? 1 : -1);
    }
  }

  function onDoubleClick(e: React.MouseEvent) {
    if (view.scale > 1) setView(fit);
    else zoomBy(doubleClickScale, fromCentre(e.clientX, e.clientY));
  }

  if (!image) return null;

  return (
    <dialog
      ref={dialog}
      onClose={onClose}
      onKeyDown={onKeyDown}
      aria-label={title}
      className="m-0 h-dvh max-h-none w-screen max-w-none bg-slate-950 p-0 text-white backdrop:bg-black"
    >
      <div className="flex h-full flex-col">
        <div className="flex items-center gap-2 px-3 py-2 sm:px-4">
          <p className="min-w-0 flex-1 truncate text-sm text-slate-300">
            {images.length > 1 && (
              <span className="mr-2 font-medium text-white">
                {t('gallery.counter', { n: index + 1, total: images.length })}
              </span>
            )}
            {title}
          </p>
          <ToolButton
            label={t('gallery.zoomOut')}
            onClick={() => zoomBy(1 / 1.5)}
            disabled={view.scale === 1}
          >
            −
          </ToolButton>
          <span className="w-12 text-center text-xs tabular-nums text-slate-300">
            {Math.round(view.scale * 100)}%
          </span>
          <ToolButton
            label={t('gallery.zoomIn')}
            onClick={() => zoomBy(1.5)}
            disabled={view.scale === maxScale}
          >
            +
          </ToolButton>
          <ToolButton
            label={t('gallery.resetZoom')}
            onClick={() => setView(fit)}
            disabled={view.scale === 1}
          >
            ⤢
          </ToolButton>
          <ToolButton label={t('common.close')} onClick={onClose}>
            ✕
          </ToolButton>
        </div>

        <div
          ref={stage}
          className={cn(
            'relative flex flex-1 touch-none items-center justify-center overflow-hidden select-none',
            view.scale > 1 ? (dragging ? 'cursor-grabbing' : 'cursor-grab') : 'cursor-zoom-in',
          )}
          onPointerDown={onPointerDown}
          onPointerMove={onPointerMove}
          onPointerUp={onPointerUp}
          onPointerCancel={onPointerUp}
          onDoubleClick={onDoubleClick}
        >
          <img
            src={image.url}
            alt={t('gallery.photo', { n: index + 1 })}
            draggable={false}
            className={cn(
              'max-h-full max-w-full object-contain will-change-transform',
              !dragging && 'transition-transform duration-150',
            )}
            style={{ transform: `translate(${view.x}px, ${view.y}px) scale(${view.scale})` }}
          />

          {images.length > 1 && (
            <>
              <ArrowButton
                side="left"
                label={t('gallery.previous')}
                onClick={() => go(-1)}
                className={darkArrow}
              />
              <ArrowButton
                side="right"
                label={t('gallery.next')}
                onClick={() => go(1)}
                className={darkArrow}
              />
            </>
          )}
        </div>

        <p className="px-4 py-2 text-center text-xs text-slate-400">{t('gallery.hint')}</p>
      </div>
    </dialog>
  );
}

function ToolButton({
  label,
  onClick,
  disabled,
  children,
}: {
  label: string;
  onClick: () => void;
  disabled?: boolean;
  children: string;
}) {
  return (
    <button
      onClick={onClick}
      disabled={disabled}
      aria-label={label}
      title={label}
      className="flex size-10 items-center justify-center rounded-full text-lg hover:bg-white/10 disabled:opacity-40 disabled:hover:bg-transparent"
    >
      {children}
    </button>
  );
}
