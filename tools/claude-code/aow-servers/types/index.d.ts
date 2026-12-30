export type Side = { name: string; troops: number; dead: number }
export type Battle = { id: number; name: string; stage: string; days: number; sides: Side[]; winner: string | null }
export type Snapshot = {
  at: number // when it was read, ms since 1970
  ok: boolean
  error: string | null
  day: number
  season: number | null
  daysLeft: number | null
  online: string[]
  players: number
  wars: number
  open: Battle[]
  ended: Battle[]
  bot: string | null // the last line of the trade bot's log
}

declare module 'claude-code' {
  interface PluginState {
    'aow-servers': { snapshot: Shaped<Snapshot | null> }
  }
}
