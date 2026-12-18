-- Art of War's magistrates in the game (docs/CITIES.md "In the game"). The strategic world keeps a magistrate in every town a nation holds; the
-- game mod writes what they need to know, each strategic day, into this mod's cities.json (src/ArtOfWar.Core/Hosting/CityFeed.cs). Where an enemy
-- army is at a town or a day's march from it, its magistrate has the town's gates closed and locked; once the danger has passed, the gates they
-- locked are unlocked again. Where one of the besiegers' spies has opened a gate, it stands open.
--
-- KenshiLua (built into Meitou) runs this in the world's tick, so on a server the server's world does it, and the gates' orders reach every
-- player. A game that runs no nations of its own has no cities.json, and this does nothing there. Players' own gates are never touched.
local RADIUS = 2000 -- how far from a town's centre its gates may stand, in the game's units
local EVERY = 5     -- game seconds between two looks at cities.json

local locked = {}   -- the gates this script locked and has not unlocked: building id -> true
local seen = nil    -- the strategic day last acted on

local function read()
  local f = io.open("cities.json", "r")
  if not f then return nil end
  local text = f:read("*a")
  f:close()
  local doc = json.decode(text)
  if type(doc) ~= "table" or type(doc.places) ~= "table" then return nil end
  return doc
end

-- The town's gates: within RADIUS of its centre, whole, and not a player's.
local function gatesOf(place)
  local out = {}
  for _, d in ipairs(getGameWorld():getObjectsWithinSphere({ x = place.x, z = place.z }, RADIUS, itemType.DOOR) or {}) do
    if d:isGate() and not d:isBroken() and not d:isPlayer() then out[#out + 1] = d end
  end
  return out
end

local function keep(place)
  for _, g in ipairs(gatesOf(place)) do
    local id = g.building or g.id
    if place.opened then -- treachery: one of the besiegers' own opened it
      if g:isLocked() then g:unlockDoor() end
      if not g:isOpen() then g:openDoor() end
      locked[id] = nil
    elseif place.threat then
      if g:isOpen() then g:closeDoor() end
      if not g:isLocked() then
        g:lockDoor()
        locked[id] = true
      end
    elseif locked[id] then
      g:unlockDoor()
      locked[id] = nil
    end
  end
end

Meitou.spawn(function()
  while true do
    local doc = read()
    if doc and doc.day ~= seen then
      seen = doc.day
      for _, place in ipairs(doc.places) do keep(place) end
    end
    Meitou.wait(EVERY)
  end
end)
