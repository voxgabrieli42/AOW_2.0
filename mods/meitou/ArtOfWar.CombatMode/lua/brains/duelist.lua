-- Skilled fighters (melee defence and dexterity) time parries and dodge more, and riposte when they can.
return {
  name = "duelist",
  priority = 10,
  match = function(me)
    return me.stats.melee_defence >= 40 and me.stats.dexterity >= 30
  end,
  decide = function(me, foe, ctx)
    if me.exhausted then
      return { guard = "dodge", retreat = true }
    end
    if foe.open then
      return { guard = "auto", heavy = false }   -- quick strikes into the opening
    end
    if foe.attacking then
      local skill = (me.stats.dexterity + me.stats.melee_defence) / 200
      local r = ctx.roll()
      if r < 0.25 + skill * 0.5 then return { guard = "parry" } end
      if me.stamina > me.max_stamina * 0.4 and r < 0.85 then return { guard = "dodge" } end
      return { guard = "block" }
    end
    return { guard = "block", heavy = foe.poise < foe.max_poise * 0.3 }
  end,
}
