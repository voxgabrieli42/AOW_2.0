// The camera: where it looks (x, y on the map) and how much it takes in (radius, in map units).
// It follows the shot like a weight on a spring that never overshoots, so it starts and stops gently.
// The step is the exact solution of that spring, so 30 and 60 frames a second move alike.
const OMEGA = 3.2; // how stiff the spring is: about a second and a half to settle

function spring(value, speed, goal, dt) {
  const gap = value - goal, c = speed + OMEGA * gap, e = Math.exp(-OMEGA * dt);
  return [goal + (gap + c * dt) * e, (speed - OMEGA * c * dt) * e];
}

export function stepCamera(cam, to, dt) {
  if (!cam) return { x: to.x, y: to.y, radius: to.radius, vx: 0, vy: 0, vr: 0 };
  const [x, vx] = spring(cam.x, cam.vx ?? 0, to.x, dt), [y, vy] = spring(cam.y, cam.vy ?? 0, to.y, dt);
  const [lr, vr] = spring(Math.log(cam.radius), cam.vr ?? 0, Math.log(to.radius), dt); // zoom by ratios, not by units
  return { x, y, radius: Math.exp(lr), vx, vy, vr };
}

// A glide between places far apart is a blur of map; those are cut to instead. Far: the new shot's middle lies
// well outside what either picture shows.
export function needsCut(cam, to) {
  if (!cam) return false;
  return Math.hypot(to.x - cam.x, to.y - cam.y) > 2.5 * Math.max(cam.radius, to.radius);
}

// The shot as the controller's zoom leaves it.
export const fit = (shot, zoom = 1) => ({ ...shot, radius: Math.min(700, Math.max(20, shot.radius / zoom)) });

// Map point to pixel: the shot's middle is the middle of the box, and its radius reaches the box's short edge.
export function project(cam, box, wx, wy) {
  const k = Math.min(box.w, box.h) / (2 * cam.radius);
  return [box.x + box.w / 2 + (wx - cam.x) * k, box.y + box.h / 2 + (wy - cam.y) * k];
}
export const scaleOf = (cam, box) => Math.min(box.w, box.h) / (2 * cam.radius);
