// The stage: everything between the map as it is read and the scene that is drawn.
// It keeps the steps of the world (timeline), lets the director choose the shot, and moves the camera there:
// gliding when the shot is near, dipping to dark and coming back when it is across the map.
// The page in the browser and the renderer that feeds the stream both run this, so they show the same thing.
import { createTimeline } from './timeline.js';
import { createDirector, shotByKey } from './director.js';
import { stepCamera, needsCut, fit } from './camera.js';

const CUT = 0.5; // seconds a cut takes: half to go dark, half to come back

export function createStage() {
  const timeline = createTimeline(), director = createDirector();
  let cam = null, cut = null, cuts = null, last = null, onAir = null, since = 0, held = null;

  // doc: the map as just read. now: seconds on any steady clock. state: what the controller has set.
  function push(doc, now, state) { timeline.push(doc, now, timeline.step() + (state?.delaySeconds ?? 0) + 5); }

  function scene(now, state) {
    const frame = timeline.at(timeline.playhead(now, state.delaySeconds));
    if (!frame) return null;
    if (cuts != null && state.cuts !== cuts) director.next();
    cuts = state.cuts;
    const view = { ...frame.doc, assets: [...frame.armies, ...frame.others] }; // the armies where they are drawn, so a followed army is followed smoothly
    // With a server directing (state.air), every stage shows the shot it names; if this copy of the map does not
    // have it yet, the shot already held stays. Alone, the stage directs itself.
    held = state.air ? shotByKey(view, state.air.key, state) ?? (held && (shotByKey(view, held.key, state) ?? held)) ?? shotByKey(view, 'overview') : director.pick(view, now, state);
    const shot = fit(held, state.mode === 'free' ? 1 : state.zoom);
    const dt = last == null ? 0 : Math.min(0.25, Math.max(0, now - last)); last = now;

    if (!cut && onAir != null && shot.key !== onAir && needsCut(cam, shot)) cut = { at: now, done: false };
    if (shot.key !== onAir) since = now;
    onAir = shot.key;
    let fade = 0;
    if (cut) {
      const p = (now - cut.at) / CUT;
      if (p >= 0.5 && !cut.done) { cam = stepCamera(null, shot, 0); cut.done = true; }
      else if (cut.done) cam = stepCamera(cam, shot, dt);
      if (p >= 1) cut = null; else fade = 1 - Math.abs(1 - 2 * p);
    } else cam = stepCamera(cam, shot, dt);

    return { doc: frame.doc, armies: frame.armies, others: frame.others, cam, shot, fade, now, since, state };
  }

  return { push, scene };
}
