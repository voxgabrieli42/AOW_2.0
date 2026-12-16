-- Big hitters (high strength, low dexterity) trade blows: heavy swings, rarely guard, never retreat while poise holds.
return {
  name = "brute",
  priority = 5,
  match = function(me)
    return me.stats.strength >= 45 and me.stats.dexterity < 30
  end,
  decide = function(me, foe, ctx)
    if me.poise < me.max_poise * 0.2 then
      return { guard = "block", retreat = true }
    end
    return { guard = foe.attacking and ctx.roll() < 0.3 and "block" or "none", heavy = me.stamina > me.max_stamina * 0.35 }
  end,
}
