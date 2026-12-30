# Single combat in battles

Two people fight alone while their armies watch or fight on around them. Built in `strategic-server/src/duel.js` and, the same to the last bit, in
`src/ArtOfWar.Core/Duels.cs`; played from the client's **Battle** page or from the game's console. It is part of [battles](BATTLES.md).

It was asked for on 2026-12-17 with the mechanics of *Total War: Three Kingdoms* as a quick reference, to follow historical rules and codes of honour. No
such code governed all of them: there are written rules (judicial and chivalric combat in Europe, Muslim jurists, Indian epics), customs that chroniclers
tell, and conventions of novels and games. So every rule below says which of the three it is:

- **H**, history: a rule or a practice in a source of its time.
- **B**, a blend: the pieces are historical and come from different places.
- **G**, a convention of games or novels.

Chinese histories hold no procedure for a duel. They have the leave of the commander, champions chosen by name, challenges used as bait, and punishment for
whoever fights without orders. None of the Chinese duels we checked is of the Warring States proper. No number of *Three Kingdoms* could be verified, so
every number here is our own. The research, with what could not be checked, is in
[Duelos históricos y código de honor](../genesis/reports/Duelos%20hist%C3%B3ricos%20y%20c%C3%B3digo%20de%20honor.md) (Spanish).

## How it goes

1. **The challenge.** In the parley, or while the orders are given, the one who leads an army may offer the other leader single combat **with terms**: the army
   of whoever falls withdraws. Once the fight has begun, anybody who serves in an army there may call out anybody of the other side, for the two alone. There is
   one duel at a time in a battle, and two days between one and the next.
2. **The answer.** Somebody nobody plays answers at once, by their temper and the odds; only the bold meet somebody of a lower station. A player has two days, or until the fight begins for an offer with terms.
3. **The ring.** With terms, the battle waits and both armies watch. In the fight, the lines open round the two; the rest goes on. Neither takes part in
   anything else meanwhile, and nobody else strikes at them.
4. **The charge.** Two people with horses, on ground where horses can run, charge until one is thrown. Skill counts for half in it, so the weaker may throw
   the stronger. The other gets down too.
5. **The exchanges**, on foot, five a day. In each, both choose: press beats feint, feint beats guard, guard beats press. Whoever makes no plan fights by
   temper. Whoever does the same three times running is read by an opponent who fights by temper, the surer the better that opponent is.
6. **The drum** falls silent after seven exchanges. Until then, to leave is to flee. After it, whoever is not the stronger may leave with honour.
7. **The end**: one falls, one leaves, or night parts them after ten exchanges.

## What was asked, and what it became

| Asked for | Here | What it is, and where it comes from |
|---|---|---|
| Pick a character; a list of enemy generals who can fight, with a power meter | The Battle page lists everybody who can be called out, with the chance to fell them, to fall, and to outlast the drum, for each of your people. The meter is exact: in thousands of duels it was never more than 1.2 points off | **G**. Its root is the wish for an equal: "send us our equals", at Badr ([Ṭabarī][tabari]); "equals with equals" ([Bhīṣma Parva][bhisma]) |
| They charge until one is unhorsed, which is partly chance and hurts a little; then both on foot | The charge takes one of four marks and skill counts for half. Generals and leaders of units ride; soldiers do not | **B**: Manlius against Metius, Crispinus against Badius ([Livy][livy] 8.7, 25.18), Carrouges against Le Gris ([Froissart][froissart]) |
| The horses stay and can be mounted again | Nobody loses a horse | **G** |
| Units steer round the fight | Nobody in a duel is among the day's casualties, and the armies' blows pass them by | **B**: calling somebody to fight one against one promises that nobody else will ([al-Umm][umm]); the retainers look on ([Konjaku 25:3][konjaku]); when Xia Luqi fought, "the soldiers put down their weapons and watched" ([Jiu Wudaishi 70][xia]) |
| A character in a duel is locked down | A general in a duel leads nobody: their army fights as one without a general | **G**, from the same promise |
| Troops may break in: a grave disgrace for the whole army and its allies | Asked twice. Your armies −25 morale, your allies' −12, the enemy's +10, your nation's cohesion −8; the other nation bears a grudge and gains 3 war score, and for 60 days nobody takes your nation's word in a duel. Their fighter loses three marks | **B**: whoever helped from outside lost body and goods in the [ceremonial of 1306][crapelet] and in [Thomas of Woodstock's ordinance][twiss], and life in [Muzio][muzio]. That a whole army pays is **G** |
| Fighters and generals near them may use abilities that do no damage | The troops cheer, once: a better chance for five exchanges. War cries work as before | **B**: Bai Xiaode asked the whole army to drum and shout for him ([Jiu Tangshu 109][jiu109]) |
| Withdrawing early shames them, they leave the battle, and the alliance loses heart | To flee: your armies −8, your allies' −4, the enemy's +4, and they are out of this battle | **B**: whoever left the lists without leave was held beaten and recreant ([1306][crapelet]). The allies' morale is **G** |
| A countdown; the weaker who lasts it may leave with honour and heartens the troops | The drum. The weaker (who wins fewer than four in ten of those decided) who leaves after it, or lasts until night: their army +5 morale, and their side fights a tenth better for three days | **G**. The nearest is two who stop as equals: [Konjaku 25:3][konjaku], and Hector and Ajax, whom the heralds part because "night is now falling" ([Iliad 7][iliad]) |
| Whoever loses leaves the battle, and the retinue loses heart | The fallen's army −10 morale, the rest of their side −4, its allies −2 | **H**: a champion's fall takes the army's spirit (奪氣): Wu Mingche to Xiao Moho, 573 ([Chen shu 31][chen]); Yan when Shan Tinggui was taken ([Tongjian 268][tongjian]) |
| The winner's army and allies gain heart | +6, and +3 for allies; 2 war score | **H**: Crispinus gave the Romans their spirits back ([Livy][livy] 25.18) |
| The winner regains health, more the faster they won | Two marks of the winner's hurts leave no wound after a victory on the first day, one after a later one; a winner with fewer than that has an earlier wound of this battle healed | **G** |
| Who falls may be only wounded, and stands less afterwards | Killed outright 35 times in 100 (55 if they were hurt already); otherwise at the winner's mercy: spared, taken, or killed. Who lives is hurt for 120 days: one mark less in a duel, and one wound less before they fall in a battle | **B**: Yan Liang was killed ([Sanguozhi 36][sgz36]), Shan Tinggui taken ([Tongjian 268][tongjian]), Taishi Ci untied ([Sanguozhi 49][sgz49]). That they are weaker afterwards is **G** |

## The code of honour

1. **Nobody fights alone without leave.** Whoever leads your army gives it. A general nobody plays gives it when the odds are fair; a player who leads says yes
   or no to everybody (`duel_leave`). **H**: Wu Qi beheaded a man who ran ahead of the line and brought back two heads: "a picked man, yes; but it was not my
   order" ([Wei Liaozi][wei]). The Jin command refused Wei Qi ([Zuozhuan, Xuan 12][xuan12]); Manlius asked his general first, and Torquatus had his own son
   killed for a victory without leave ([Livy][livy] 7.10, 8.7); for most jurists it needs the emir's ([al-Mughnī][mughni]).
2. **Equals meet equals.** To refuse an equal before your own troops costs your army 4 morale. It costs nothing to refuse somebody of a lower station (a soldier is below
   whoever leads a unit or a detachment, and they below a general or a high officer), somebody far better (who would win 65 of every 100 decided), or somebody whose nation broke into a duel; nor does it cost a ruler anything. **B**: Crispinus was shamed
   by his own riders into fighting ([Livy][livy] 25.18), and that is not Chinese: nobody blamed Liu Bang, who would "rather contend in wits than in strength"
   ([Shiji 7][shiji]), and Li Guangbi held that it was "not for a senior general" ([Jiu Tangshu 109][jiu109]). A player who is away loses nothing by silence.
3. **While two fight, nobody else does**, and **help without a blow is allowed**: above.
4. **To leave while the drum beats is to flee**, and so it is to march the troops away, to disband them or to leave the nation in the middle of a duel. Until it is over
   nobody can give a fighter another post, jail or expel them, and a commander sent to take over waits. **G**, above.
5. **Night parts them.** Neither has lost. **B**: a custom of epics ([Iliad 7][iliad]). It is not European law: Muzio gives the day for the proof, and no draw.
6. **The fallen lie at the winner's mercy.** Each fighter says beforehand what they will do. To kill somebody who lies beaten is a grudge for their nation. **H**
   for the three fates, **G** for the grudge.
7. **A ruler is never killed or taken**, nor is a player: their guard carries them off. **H** for rulers: "to hurt a ruler is punishable" (傷國君有刑,
   [Zuozhuan, Cheng 16][cheng16]); Guo Si's riders carried him off when Lü Bu had wounded him ([Sanguozhi 7][sgz7], the note). **G** for players.
8. **Terms bind whoever made them.** Whether a beaten army withdraws goes by its nation's honour (builders 95 %, warmongers 85 %, opportunists 40 %), as
   before. **H**: in 583 each side sent one man, and when Shi Wansui came back with the Turk's head the Turks left ([Suishu 53][sui]).

## The numbers

| | |
|---|---|
| Marks, what a fighter can take | 4; one less for each wound of this battle, one less while hurt; never under 2 |
| Might | skill + 0.15 × legend |
| A blow lands | 70 %; +10 for each who presses, −20 for each who guards |
| It is whose | `0.5 + 0.5x / (1 + \|x\|)`, with x = 1.3 × (difference of might ± 0.2 for the better choice + 0.1 for a cheer); in the charge, x = 1.3 × half the difference |
| It takes two marks, not one | 25 %; 40 % when pressing, 10 % when guarding |
| By temper | press 0.2 + 0.4t, guard 0.45 − 0.3t (+0.15 when behind), feint the rest |
| Leaves by default | the bold (over 0.6) never, the timid (under 0.2) when badly hurt, others and players when honour lets them |
| Who looks for a duel in the fight | a general nobody plays, each day: 20 % warmonger, 10 % opportunist, 7 % builder, × (0.5 + temper), × 1.5 when losing; and only if the odds are even, or four in ten when losing |
| Breaks in | whoever nobody plays, when their fighter is down to the last mark and behind: each day (1 − the nation's honour) × 0.35 |

## What was measured

With the final rules, by scripts that fight the real code (thousands of duels; battles of 900 against 900).

- **No choice is always best.** Between equals, against somebody who fights by temper: always pressing wins 47.5 % and loses 48.0 %; guarding 23.6 and 40.7, but
  still stands at the drum 78 % of the time; feinting 38.3 and 58.0; a mixed plan 43.8 and 44.3; temper 45.5 and 44.3. One against another, pressing beats feinting
  71 % of the time, feinting beats guarding 73 %, guarding beats pressing 57 %.
- **What it is worth**, as how many more enemies the army can then match: felling their general +21 %; having yours felled, the same for them; fleeing −17 %; breaking in
  −10 %; the weaker leaving with honour +2 %. A general of skill 0.8 who calls out one of 0.5 gains 7 %. The weaker of those two who calls out and stands loses
  6 %, and who guards and leaves with honour gains 7 %: a duel can save a weaker army, at a risk.
- **Worlds nobody plays**, thirty of 2,500 days each, before and after:

  | | Before | With duels |
  |---|---|---|
  | Wars | 25,657 | 25,408 |
  | Empires proclaimed | 362 | 364 |
  | Nations that collapse | 129 | 124 |
  | Armies routed | 18,615 | 19,177 |
  | Days of a battle between two leaders, mean | 6.1 | 7.0 |
  | Duels fought, and people killed in them | 2,008, 1,107 | 2,470, 879 |
  | Terms broken | 525 | 188 |

  The first four differ by less than chance does from one world to the next. A third of the battles between two leaders see a duel. Of the 2,470, 862 ended in a
  death, 270 with the fallen spared and 295 with them taken; 232 times somebody left with honour and 177 times fled; 55 lasted until night, 55 were broken into (17
  killed there), and 524 ended because the battle did or an army left it.

## Playing it

**In the client**, the Battle page (陣前) follows every battle of your nation: whom to call out, the challenge to answer, the duel told blow by blow, the plan, when to leave,
what to do with the fallen, the cheer, and the two disgraces, which say what they cost and need a second press. Its slip is marked when somebody calls you out.

**In the game**, a player who is called out reads it in the chat and can answer there. Any order works as `nation order <type> [key=value …]`:

| Order | Who | Fields |
|---|---|---|
| `duel` | Whoever leads, before the fight; anybody who serves there, in it | `member` (who fights; yourself), `target` (whom; their general) |
| `answer_duel` | Who was called out | `on=yes`, `on=no` |
| `duel_plan` | Who fights, or who commands a fighter nobody plays | `order`: one to five of `p` press, `g` guard, `f` feint, an exchange each, or `temper`; `as`: `honour`, `stand`, `hurt`; `method`: `spare`, `take`, `kill` |
| `duel_withdraw` | The same | |
| `duel_cheer` | Whoever commands the troops, not the one who fights | |
| `duel_strike` | Whoever commands the troops | `force=yes`, or it is refused |
| `duel_leave` | Whoever commands the troops | `on=yes`, `on=no` |

`army` may be left out: it is the one they serve in. `/v1/realm` shows each battle's `duel` to everybody who may see the battle, without the plans, and its `room` to each
member: who can fight, the odds, whether leave is needed and what refusing costs. The events are `challenge`, `duel`, `duel_foul` and `terms_broken`.

## How it is checked

- `strategic-server/test/duel.test.js`: the rules one by one, and that looking at the odds changes nothing.
- `test/ArtOfWar.Core.Tests/DuelTests.cs`, from `tools/trace/duels.trace.mjs`: eighteen battles full of duels with orders made up at random, each day, what the officers see
  and a save in the middle of a fight, the same in C# as in Node; the meter bit by bit; a challenged player hears of it and answers in a few words.
- `tools/meitou/Smoke` (see [MEITOU.md](../platform/MEITOU.md#how-it-is-checked)): in a real Meitou 0.31.1 world a player is called out, their game tells them once, and what they type begins
  the duel.
- `client/desktop/test/battle.test.js`: the page over the real rules. `client/desktop/scripts/e2e-battle.mjs [outDir]`: the same in the real window, pressed as a player would
  (Linux, with Xvfb; two ports, from `AOW_E2E_PORT`).

- `tools/parity/upgrade.sh <commit>`: worlds saved by an older version, with a battle of its kind at every stage and its duels agreed, fought and refused, go on for 60 days the
  same in C# as in Node, and are shown the same. Run by hand before a server is updated; on 2026-12-17, 109 worlds of the version the beta ran.

Not checked: a duel between two people at two computers.

## Left out

- **A champion in one's place.** A general can be called out, and can refuse; they cannot send somebody else yet. It has the best sources of all that is left out
  (Wu Mingche chose Xiao Moho, Li Guangbi chose Bai Xiaode).
- **The challenge as bait**: to turn and run so that they follow into an ambush, or to insult a general until they leave a good position ([Shiji 7][shiji]).
- **The duel on the ground**, with the two characters walking out between the lines in the game. Battles are numbers for now; see the layers in [BATTLES.md](BATTLES.md).

[bhisma]: https://en.wikisource.org/wiki/The_Mahabharata/Book_6:_Bhishma_Parva/Section_I
[chen]: https://zh.wikisource.org/wiki/陳書/卷31
[cheng16]: https://zh.wikisource.org/wiki/春秋左傳正義/卷28
[crapelet]: https://archive.org/stream/crmoniesdesgage00ixgoog/crmoniesdesgage00ixgoog_djvu.txt
[froissart]: https://archive.org/stream/chroniclesofenglandjohnes2/chroniclesofenglandjohnes2_djvu.txt
[iliad]: https://www.gutenberg.org/cache/epub/2199/pg2199.txt
[jiu109]: https://zh.wikisource.org/wiki/舊唐書_%28維基文庫點校本%29/卷109
[konjaku]: https://hon-yak.net/25-3/
[livy]: https://raw.githubusercontent.com/PerseusDL/canonical-latinLit/master/data/phi0914/phi001/phi0914.phi001.perseus-lat3.xml
[mughni]: https://shamela.ws/book/8463/4131
[muzio]: https://archive.org/stream/bub_gb_DDHGgA3IUZoC/bub_gb_DDHGgA3IUZoC_djvu.txt
[sgz36]: https://zh.wikisource.org/wiki/三國志/卷36
[sgz49]: https://zh.wikisource.org/wiki/三國志/卷49
[sgz7]: https://zh.wikisource.org/wiki/三國志/卷07
[shiji]: https://zh.wikisource.org/wiki/史記/卷007
[sui]: https://zh.wikisource.org/wiki/隋書/卷53
[tabari]: https://ar.wikisource.org/wiki/تاريخ_الطبري/الجزء_الثاني
[tongjian]: https://zh.wikisource.org/wiki/資治通鑒_%28胡三省音注%29/卷268
[twiss]: https://archive.org/stream/blackbookofadmir0001sirt/blackbookofadmir0001sirt_djvu.txt
[umm]: https://ar.wikisource.org/wiki/كتاب_الأم/كتاب_الحكم_في_قتال_المشركين_ومسألة_مال_الحربي/الخلاف_فيمن_تؤخذ_منه_الجزية_ومن_لا_تؤخذ
[wei]: https://zh.wikisource.org/wiki/尉繚子/全覽
[xia]: https://zh.wikisource.org/wiki/舊五代史_%28維基文庫點校本%29/卷70
[xuan12]: https://zh.wikisource.org/wiki/春秋左傳註疏_%28底本不詳%29/宣公/十二年
