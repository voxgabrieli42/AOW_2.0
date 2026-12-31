-- The brain every NPC fighter gets unless a higher-priority brain matches it.
-- Called five times a second for each NPC fighting near a combat-mode player.
-- Return a table: guard = "auto" | "none" | "block" | "parry" | "dodge", heavy = true/false, retreat = true/false.
return {
  name = "default",
  priority = 0,
  decide = function(me, foe, ctx)
    -- Out of breath: back off and let the game's own defence do what it can.
    if me.exhausted then
      return { guard = "none", retreat = foe.distance < 40 }
    end
    -- The player is open after a parry or out of stamina: punish with a heavy blow.
    if foe.open or foe.exhausted then
      return { guard = "auto", heavy = true }
    end
    -- The player is swinging: guard, if there is stamina to spare.
    if foe.attacking and me.stamina > me.max_stamina * 0.3 then
      return { guard = "block" }
    end
    -- Low on stamina: keep distance to get it back.
    if me.stamina < me.max_stamina * 0.25 then
      return { guard = "block", retreat = true }
    end
    return { guard = "auto", heavy = ctx.roll() < 0.15 }
  end,
}
