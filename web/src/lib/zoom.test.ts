import { describe, expect, it } from 'vitest';
import { fit, keepInside, maxScale, moveBy, zoomAt } from './zoom';

const stage = { width: 800, height: 600 };

describe('zoomAt', () => {
  it('zooms around the centre without moving the photo', () => {
    expect(zoomAt(fit, 2, { x: 0, y: 0 }, stage)).toEqual({ scale: 2, x: 0, y: 0 });
  });

  it('keeps the point under the cursor in place', () => {
    const at = { x: 100, y: -50 };
    const view = zoomAt(fit, 2, at, stage);
    // The photo point that was under the cursor: (at - offset) / scale, before and after.
    expect((at.x - view.x) / view.scale).toBeCloseTo(at.x);
    expect((at.y - view.y) / view.scale).toBeCloseTo(at.y);
  });

  it(`never goes past ${maxScale}x or below 1x`, () => {
    expect(zoomAt(fit, 100, { x: 0, y: 0 }, stage).scale).toBe(maxScale);
    expect(zoomAt({ scale: 3, x: 200, y: 100 }, 0.01, { x: 0, y: 0 }, stage)).toEqual(fit);
  });

  it('shows the corner, without empty space, when zooming in at the bottom right', () => {
    const view = zoomAt(fit, 2, { x: 10_000, y: 10_000 }, stage);
    expect(view).toEqual({ scale: 2, x: -400, y: -300 });
  });
});

describe('moveBy', () => {
  it('does not move a photo that is not zoomed (a drag is a swipe then)', () => {
    expect(moveBy(fit, 50, 20, stage)).toBe(fit);
  });

  it('moves a zoomed photo, but not past its edges', () => {
    const zoomed = { scale: 2, x: 0, y: 0 };
    expect(moveBy(zoomed, 50, -20, stage)).toEqual({ scale: 2, x: 50, y: -20 });
    expect(moveBy(zoomed, 5000, -5000, stage)).toEqual({ scale: 2, x: 400, y: -300 });
  });
});

describe('keepInside', () => {
  it('centres a photo at 1x', () => {
    expect(keepInside({ scale: 1, x: 30, y: -30 }, stage)).toEqual({ scale: 1, x: 0, y: 0 });
  });
});
