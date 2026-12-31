// A pane beside the chat with the Art of War servers on this machine: the war's day and season, who is online,
// the battles going on and the last ones fought, and the Crimson Caravan bot. It reads the live map API every 10 seconds.
import { atom, read, update } from 'claude-code'
import type { EngineInterface, Register } from 'claude-code'

import type { Battle, Snapshot } from '../types'

const PANE = 'aow-servers'
const MAP = 'http://127.0.0.1:4043'
// Path of the Crimson Caravan bot's log; its last line is shown in the pane. Empty = the line is left out. Hooks have no environment access, so edit it here.
const BOT_LOG = ''
const EVERY = 10_000

const snapshot = atom({ plugin: 'aow-servers', key: 'snapshot' } as const, null as Snapshot | null, { shape: 'snapshot-1' })

type Doc = {
  day: number
  wars: unknown[]
  players: { name: string; online: boolean }[]
  battles?: { id: number; name: string; stage: string; days: number; result: { winner: number | null } | null; sides: { name: string | null; faction: number; troops: number; dead: Record<string, number> }[] }[]
}
type Season = { n: number; secondsLeft: number }

const battleOf = (b: NonNullable<Doc['battles']>[number]): Battle => ({
  id: b.id,
  name: b.name,
  stage: b.stage,
  days: b.days,
  sides: b.sides.map(s => ({ name: s.name ?? '?', troops: s.troops, dead: Math.round(Object.values(s.dead).reduce((x, y) => x + y, 0)) })),
  winner: b.result?.winner == null ? null : b.sides.find(s => s.faction === b.result?.winner)?.name ?? '?',
})

async function lastLine($: EngineInterface): Promise<string | null> {
  if (!BOT_LOG) return null
  try {
    const { size } = await $.fs.stat(BOT_LOG)
    const offset = Math.max(0, size - 2048)
    const tail: string = await $.fs.read(BOT_LOG, { offset, length: size - offset })
    return tail.trim().split('\n').at(-1)?.slice(0, 160) ?? null
  } catch {
    return null
  }
}

async function poll($: EngineInterface): Promise<void> {
  const at = await $.clock.now()
  let next: Snapshot
  try {
    const [m, s] = await Promise.all([$.http.fetch(`${MAP}/v1/map`, { timeoutMs: 8000 }), $.http.fetch(`${MAP}/v1/season`, { timeoutMs: 8000 })])
    if (!m.ok) throw new Error(`the map answered ${m.status}`)
    const doc = JSON.parse(m.text) as Doc
    const season = s.ok ? (JSON.parse(s.text) as Season) : null
    const battles = (doc.battles ?? []).map(battleOf)
    next = {
      at, ok: true, error: null, day: doc.day,
      season: season?.n ?? null, daysLeft: season ? Math.round(season.secondsLeft / 86400) : null,
      online: doc.players.filter(p => p.online).map(p => p.name), players: doc.players.length, wars: doc.wars.length,
      open: battles.filter(b => b.stage !== 'over').slice(0, 8), ended: battles.filter(b => b.stage === 'over').slice(0, 5),
      bot: await lastLine($),
    }
  } catch (err) {
    const before = await read($, snapshot)
    next = { ...(before ?? { day: 0, season: null, daysLeft: null, online: [], players: 0, wars: 0, open: [], ended: [] }), at, ok: false, error: String((err as Error)?.message ?? err).slice(0, 120), bot: await lastLine($) }
  }
  await update($, snapshot, () => next)
}

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    await $.command.register({ name: 'aow', description: 'Show the Art of War servers in a pane' })
    void $.ui.open({ id: PANE, title: 'Art of War' })
    void poll($)
    $.clock.every(EVERY, () => void poll($))
    return next(e)
  })

  on('command.run', { command: 'aow' }, async $ => {
    await poll($)
    await $.ui.open({ id: PANE, title: 'Art of War' })
    return { text: 'Art of War pane opened.' }
  })

  on('ui.render', { component: 'Pane', requestId: PANE }, async ($, e) => {
    const { Box, Text } = $.ui.resolve(e)
    const s = await read($, snapshot)
    if (!s) return <Text dimColor>Reading the servers…</Text>
    const age = Math.max(0, Math.round(((await $.clock.now()) - s.at) / 1000))
    const line = (b: Battle) => `${b.name} · ${b.stage} · day ${b.days}: ${b.sides.map(x => `${x.name} ${x.troops} (dead ${x.dead})`).join(' vs ')}`

    return (
      <Box flexDirection="column">
        <Text bold color={s.ok ? 'green' : 'red'}>
          {s.ok ? '● running' : '● not answering'} <Text dimColor>· read {age} s ago</Text>
        </Text>
        {s.error && <Text color="red">{s.error}</Text>}
        <Text>
          Day {s.day}
          {s.season != null && ` · season ${s.season}, ${s.daysLeft} days left`} · {s.wars} wars
        </Text>
        <Text>
          Online {s.online.length}/{s.players}: <Text dimColor={!s.online.length}>{s.online.length ? s.online.join(', ') : 'nobody'}</Text>
        </Text>
        <Text bold>Battles now ({s.open.length})</Text>
        {s.open.length === 0 && <Text dimColor>none</Text>}
        {s.open.map(b => <Text color={b.stage === 'fight' ? 'red' : 'yellow'}>{line(b)}</Text>)}
        <Text bold>Last fought</Text>
        {s.ended.length === 0 && <Text dimColor>none yet</Text>}
        {s.ended.map(b => <Text dimColor>{b.winner ? `${b.winner} won ` : 'no winner '}{line(b)}</Text>)}
        <Text bold>Trade bot</Text>
        <Text dimColor>{s.bot ?? 'no log'}</Text>
      </Box>
    )
  })
}
