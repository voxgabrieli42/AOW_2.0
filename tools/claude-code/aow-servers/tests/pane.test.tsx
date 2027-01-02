import { expect, test } from 'claude-code/testing'

const PANE = {
  plugin: 'aow-servers',
  component: 'Pane',
  requestId: 'aow-servers',
  props: { title: 'Art of War', isFocused: false, bodyColumns: 80, placement: 'dock', scroll: { offset: 0, bodyRows: 30 }, view: {} },
} as const

const MAP = {
  day: 23370, wars: [1, 2],
  players: [{ name: 'Cao Cao', online: true }, { name: 'Player', online: false }],
  battles: [
    { id: 2, name: 'Battle of Dunosh', stage: 'fight', days: 3, result: null, sides: [{ name: 'Wei', faction: 1, troops: 120, dead: { cut: 10, arrow: 4 } }, { name: 'Shu', faction: 2, troops: 80, dead: { cut: 20 } }] },
    { id: 1, name: 'Battle of Holul', stage: 'over', days: 9, result: { winner: 2 }, sides: [{ name: 'Wei', faction: 1, troops: 0, dead: { cut: 50 } }, { name: 'Shu', faction: 2, troops: 60, dead: { blunt: 5 } }] },
  ],
}

test('the pane shows the day, who is online and the battles from the map API', async ($, on) => {
  on('command.register', () => ({ value: { command: 'aow' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('clock.now', () => ({ value: 1_000_000 }))
  on('http.fetch', (_, e) => ({ value: { status: 200, ok: true, headers: {}, text: JSON.stringify(e.url.endsWith('/v1/season') ? { n: 1, secondsLeft: 86400 * 50 } : MAP) } }))
  on('fs.stat', () => { throw new Error('no log here') })

  await $.command.run({ command: 'aow', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ type: 'Text', text: /Day 23370/ }))?.text).toContain('season 1, 50 days left')
  expect((await ui.find({ type: 'Text', text: /Online/ }))?.text).toContain('Cao Cao')
  expect((await ui.find({ type: 'Text', text: /Dunosh/ }))?.text).toContain('Wei 120 (dead 14) vs Shu 80 (dead 20)')
  expect((await ui.find({ type: 'Text', text: /Holul/ }))?.text).toContain('Shu won')
  await ui.unmount()
})

test('when the servers answer with an error, the pane says so', async ($, on) => {
  on('command.register', () => ({ value: { command: 'aow' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('clock.now', () => ({ value: 1_000_000 }))
  on('http.fetch', () => ({ value: { status: 503, ok: false, headers: {}, text: '' } }))
  on('fs.stat', () => { throw new Error('no log here') })

  await $.command.run({ command: 'aow', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ type: 'Text', text: /not answering/ }))).toBeTruthy()
  expect((await ui.find({ type: 'Text', text: /answered 503/ }))).toBeTruthy()
  await ui.unmount()
})
