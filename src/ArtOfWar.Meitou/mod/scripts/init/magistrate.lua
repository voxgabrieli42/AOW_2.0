-- Art of War's magistrates in the game (docs/mechanics/CITIES.md "In the game"). The strategic world keeps a magistrate in every town a nation holds; the
-- game mod writes what they need to know, each strategic day, into this mod's cities.json (src/ArtOfWar.Core/Hosting/CityFeed.cs). Where an enemy
-- army is at a town or a day's march from it, its magistrate has the town's gates closed and locked; once the danger has passed, the gates they
-- locked are unlocked again. Where one of the besiegers' spies has opened a gate, it stands open.
--
-- KenshiLua (built into Meitou) runs this in the world's tick, so on a server the server's world does it, and the gates' orders reach every
-- player. A game that runs no nations of its own has no cities.json, and this does nothing there. Players' own gates are never touched.
--
-- The orders are given once a strategic day. A mod may queue only so many world actions in a tick (KenshiLua's MaxActionsPerTick, 16): when they
-- run out, or when orders were given, the magistrate looks again a few seconds later, until a look finds nothing left to do.
local RADIUS = 2000 -- how far from a town's centre its gates may stand, in the game's units
local EVERY = 5     -- game seconds between two looks at cities.json

local mine = {}        -- place id -> { x, z, gates = { [building id] = true } }: the gates this magistrate locked, which it alone unlocks
local seen = nil       -- the strategic day the orders were given for
local pending = false  -- the last look gave orders or ran out of actions: look again
local acted, spent = false, false

local function read()
  local f = io.open("cities.json", "r")
  if not f then return nil end
  local text = f:read("*a")
  f:close()
  local doc = json.decode(text)
  if type(doc) ~= "table" or type(doc.places) ~= "table" then return nil end
  return doc
end

-- A world action, queued or not: false when this tick's actions have run out.
local function act(queued)
  if queued then acted = true else spent = true end
  return queued == true
end

-- The town's gates among the doors of the world: within RADIUS of its centre, whole, and not a player's.
local function gatesOf(place, doors)
  local out, r2 = {}, RADIUS * RADIUS
  for _, d in ipairs(doors) do
    local dx, dz = d.x - place.x, d.z - place.z
    if dx * dx + dz * dz <= r2 and d:isGate() and not d:isBroken() and not d:isPlayer() then out[#out + 1] = d end
  end
  return out
end

local function keep(place, doors)
  local own = mine[place.id] or { x = place.x, z = place.z, gates = {} }
  for _, g in ipairs(gatesOf(place, doors)) do
    if spent then break end
    local id = g.building or g.id
    if place.opened then -- treachery: one of the besiegers' own opened it
      if g:isLocked() then act(g:unlockDoor()) end
      if not spent and not g:isOpen() then act(g:openDoor()) end
      if not spent then own.gates[id] = nil end
    elseif place.threat then
      if g:isOpen() then act(g:closeDoor()) end
      if not spent and not g:isLocked() and act(g:lockDoor()) then own.gates[id] = true end
    elseif own.gates[id] then
      if act(g:unlockDoor()) then own.gates[id] = nil end
    end
  end
  mine[place.id] = next(own.gates) and own or nil
end

Meitou.spawn(function()
  while true do
    local doc = read()
    if doc and (doc.day ~= seen or pending) then
      seen, acted, spent = doc.day, false, false
      local todo, listed = {}, {}
      for _, place in ipairs(doc.places) do
        listed[place.id] = true
        if place.opened or place.threat or mine[place.id] then todo[#todo + 1] = place end
      end
      for id, own in pairs(mine) do -- a town no longer held, or no longer on the game's map: its gates are let go
        if not listed[id] then todo[#todo + 1] = { id = id, x = own.x, z = own.z } end
      end
      if #todo > 0 then
        local doors = getGameWorld():getDoors() or {}
        for _, place in ipairs(todo) do
          if spent then break end
          keep(place, doors)
        end
      end
      pending = acted or spent
    end
    Meitou.wait(EVERY)
  end
end)
