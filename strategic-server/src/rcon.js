// A client for Meitou's remote console: Source RCON over TCP (MeitouClient docs/dedicated-server.md, "RCON"). One connection,
// opened when it is needed; commands go one at a time. The password crosses the connection in the clear, so use it on this machine only.
import net from 'node:net';

const AUTH = 3, EXEC = 2, AUTH_ANSWER = 2, VALUE = 0, MOST = 1 << 20; // an answer longer than that is not one of ours

export const packet = (id, type, text) => {
  const body = Buffer.from(text, 'utf8'), b = Buffer.alloc(14 + body.length);
  b.writeInt32LE(10 + body.length, 0); b.writeInt32LE(id, 4); b.writeInt32LE(type, 8); body.copy(b, 12);
  return b;
};

// Cuts a stream of bytes into packets: feed(chunk) gives those that are whole.
export function packets() {
  let buf = Buffer.alloc(0);
  return (chunk) => {
    buf = Buffer.concat([buf, chunk]); const out = [];
    while (buf.length >= 4) {
      const size = buf.readInt32LE(0); if (size < 10 || size > MOST) throw new Error('not an RCON server');
      if (buf.length < 4 + size) break;
      out.push({ id: buf.readInt32LE(4), type: buf.readInt32LE(8), text: buf.toString('utf8', 12, 4 + size - 2) });
      buf = buf.subarray(4 + size);
    }
    return out;
  };
}

export class Rcon {
  // password: the text, or a function that gives it (a file written later)
  constructor({ host = '127.0.0.1', port, password, timeout = 5000 }) { Object.assign(this, { host, port, password, timeout }); this.socket = null; this.nextId = 1; this.queue = Promise.resolve(); }

  // The answer to one command. Rejects when the server is not there, refuses the password or does not answer in time.
  command(line, { timeout = this.timeout } = {}) {
    const run = this.queue.then(() => this.#run(line, timeout));
    this.queue = run.catch(() => {});
    return run;
  }

  close() { this.socket?.destroy(); this.socket = null; }

  async #run(line, timeout) {
    if (!this.socket) await this.#open();
    const id = this.nextId; this.nextId += 2; let text = '';
    // a long answer comes in several packets: the server echoes the empty one sent after the command once it has written them all
    this.socket.write(Buffer.concat([packet(id, EXEC, line), packet(id + 1, VALUE, '')]));
    await this.#until((p) => { if (p.id === id && p.type === VALUE) text += p.text; return p.id === id + 1; }, timeout);
    return text;
  }

  async #open() {
    const password = typeof this.password === 'function' ? this.password() : this.password;
    if (!password) throw new Error('no RCON password yet');
    const s = net.connect(this.port, this.host); s.setNoDelay(true);
    const feed = packets(); this.socket = s;
    const mine = () => (this.waiting?.socket === s ? this.waiting : null); // an earlier connection may still be closing
    const end = (e) => { const w = mine(); if (w) this.waiting = null; if (this.socket === s) this.socket = null; s.destroy(); w?.reject(e); };
    s.on('data', (d) => { try { for (const p of feed(d)) if (mine()?.take(p)) { const w = mine(); this.waiting = null; w.resolve(p); } } catch (e) { end(e); } });
    s.on('error', (e) => end(e)); s.on('close', () => end(new Error('the RCON connection closed')));
    const id = this.nextId++;
    s.write(packet(id, AUTH, password));
    const answer = await this.#until((p) => p.type === AUTH_ANSWER, this.timeout);
    if (answer.id !== id) { end(new Error('wrong RCON password')); throw new Error('wrong RCON password'); }
  }

  #until(take, timeout) {
    return new Promise((resolve, reject) => {
      const s = this.socket, timer = setTimeout(() => { this.waiting = null; if (this.socket === s) this.close(); reject(new Error('the RCON server did not answer in time')); }, timeout);
      const done = (f) => (v) => { clearTimeout(timer); f(v); };
      this.waiting = { socket: s, take, resolve: done(resolve), reject: done(reject) };
    });
  }
}
