// The two pictures the broadcast makes, and what of them the environment may change.
// wide: for YouTube and Twitch, 1920x1080 at 60 frames a second unless asked otherwise (1280x720, 30 frames).
// tall: for Instagram and TikTok, 720x1280 at 30, which is what Instagram asks for.
const PRESETS = ['ultrafast', 'superfast', 'veryfast', 'faster', 'fast', 'medium'];
const whole = (v, lo, hi, usual) => { const n = Number(v); return Number.isInteger(n) && n >= lo && n <= hi ? n : usual; };

export function renditionsFrom(env) {
  const m = /^(\d{3,4})x(\d{3,4})$/.exec(String(env.BROADCAST_WIDE_SIZE ?? '').trim());
  const [w, h] = m ? [Number(m[1]), Number(m[2])] : [0, 0], sized = w >= 640 && w <= 1920 && h >= 360 && h <= 1080 && w > h && w % 2 === 0 && h % 2 === 0;
  const preset = PRESETS.includes(env.BROADCAST_X264_PRESET) ? env.BROADCAST_X264_PRESET : 'veryfast';
  return {
    wide: { width: sized ? w : 1920, height: sized ? h : 1080, fps: whole(env.BROADCAST_WIDE_FPS, 15, 60, 60), bitrate: whole(env.BROADCAST_WIDE_KBPS, 500, 20000, 6000), workers: whole(env.BROADCAST_WIDE_WORKERS, 1, 6, 2), preset },
    tall: { width: 720, height: 1280, fps: 30, bitrate: whole(env.BROADCAST_TALL_KBPS, 500, 8000, 3500), workers: 1, preset },
  };
}
