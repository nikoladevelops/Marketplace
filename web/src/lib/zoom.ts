// The maths of the photo viewer (Lightbox), kept free of React and the DOM so it can be unit tested.
//
// A view is how the photo sits on the stage: scaled around its centre, then moved by x/y pixels.
// Points are measured from the middle of the stage, where the photo's centre sits at scale 1.

export type View = { scale: number; x: number; y: number };
export type Point = { x: number; y: number };
export type Size = { width: number; height: number };

export const fit: View = { scale: 1, x: 0, y: 0 };
export const maxScale = 5;

// Never let the photo be dragged so far that the stage shows empty space beside it.
export function keepInside(view: View, stage: Size): View {
  if (view.scale <= 1) return fit;
  const maxX = (stage.width * (view.scale - 1)) / 2;
  const maxY = (stage.height * (view.scale - 1)) / 2;
  return {
    scale: view.scale,
    x: Math.min(maxX, Math.max(-maxX, view.x)),
    y: Math.min(maxY, Math.max(-maxY, view.y)),
  };
}

// Zoom by a factor while the point under the cursor (or between two fingers) stays where it is.
export function zoomAt(view: View, factor: number, at: Point, stage: Size): View {
  const scale = Math.min(maxScale, Math.max(1, view.scale * factor));
  if (scale === 1) return fit;
  const k = scale / view.scale;
  return keepInside({ scale, x: at.x - (at.x - view.x) * k, y: at.y - (at.y - view.y) * k }, stage);
}

export function moveBy(view: View, dx: number, dy: number, stage: Size): View {
  return view.scale === 1 ? view : keepInside({ ...view, x: view.x + dx, y: view.y + dy }, stage);
}
