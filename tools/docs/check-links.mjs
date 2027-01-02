// Checks the relative links of every tracked Markdown file: the target file or folder must exist, and a #anchor must match a heading of the target
// (GitHub's slugs). Links to http(s), mailto and links inside code blocks are left alone.
//   node tools/docs/check-links.mjs        exits 1 and lists the broken links
import fs from 'node:fs'; import path from 'node:path'; import { execFileSync } from 'node:child_process';
const root = execFileSync('git', ['rev-parse', '--show-toplevel'], { encoding: 'utf8' }).trim();
const files = execFileSync('git', ['ls-files', '-z', '--', '*.md'], { cwd: root, encoding: 'utf8' }).split('\0').filter(Boolean).filter((f) => fs.existsSync(path.join(root, f)));
const slug = (h) => h.trim().toLowerCase().replace(/`/g, '').replace(/\[([^\]]*)\]\([^)]*\)/g, '$1').replace(/[^\p{L}\p{N}\s_-]/gu, '').replace(/\s/g, '-');
const strip = (t) => t.replace(/^(```|~~~)[^\n]*\n[\s\S]*?^\1[^\n]*$/gm, (m) => m.replace(/[^\n]/g, ''));
const anchors = new Map(); const anchorsOf = (f) => { if (!anchors.has(f)) { const seen = new Map(), set = new Set(); for (const m of strip(fs.readFileSync(f, 'utf8')).matchAll(/^#{1,6}\s+(.+?)\s*#*$/gm)) { const s = slug(m[1]), n = seen.get(s) ?? 0; seen.set(s, n + 1); set.add(n ? `${s}-${n}` : s); } anchors.set(f, set); } return anchors.get(f); };
let links = 0, bad = [];
for (const f of files) {
  const text = strip(fs.readFileSync(path.join(root, f), 'utf8')).replace(/`[^`\n]*`/g, (m) => m.replace(/[\[\]()]/g, ' '));
  const urls = [...text.matchAll(/\]\((<[^>]+>|[^)\s]+)(?:\s+"[^"]*")?\)/g)].map((m) => m[1].replace(/^<|>$/g, '')).concat([...text.matchAll(/^\[[^\]]+\]:\s*(\S+)/gm)].map((m) => m[1]));
  for (const u of urls) {
    if (/^([a-z][a-z0-9+.-]*:|\/\/)/i.test(u)) continue; links++;
    const m = u.match(/^([^#?]*)(?:\?[^#]*)?(?:#(.*))?$/); let p = m[1], a = m[2];
    let dec = p; try { dec = decodeURI(p); } catch {}
    const target = p ? path.join(root, path.dirname(f), dec) : path.join(root, f);
    if (!fs.existsSync(target)) { bad.push(`${f}: ${u} (no such file)`); continue; }
    if (a && fs.statSync(target).isFile() && target.endsWith('.md')) { let d = a; try { d = decodeURIComponent(a); } catch {} if (!anchorsOf(target).has(d.toLowerCase())) bad.push(`${f}: ${u} (no such heading)`); }
  }
}
console.log(`${files.length} Markdown files, ${links} relative links, ${bad.length} broken`); for (const b of bad) console.log('  ' + b);
process.exit(bad.length ? 1 : 0);
