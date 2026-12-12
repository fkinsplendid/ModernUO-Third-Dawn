# Adventuring Bands — Design

Dungeons feel empty unless a player is fighting in them. Bands are NPC adventuring parties that
fight their own battles on each dungeon level, so a player walking in finds the place already
alive: steel and spell words ahead, banter, insults hurled at monsters, a band resting after a
fight. They are **NPC-only**: nobody hires, commands or trades with them.

Status: **stages 1 and 2 built**, **stage 3 begun**: Despise, Covetous, Shame, Deceit, Wrong, Destard, Fire, Hythloth and Ice have a band on every level, placed with `[GenBands` (`[GenBands clear` removes every band). Town crier news is in.

## Built on the companion system

Bands reuse the companions' fighting code (`Engines/Companions/`): warrior, bard and mage tactics,
healing, fight reading, retreat, resurrection, formation and the speech engine. What bands leave out:
hiring, wages, regard, levelling, the guild ledger, spoken orders, gates and runebooks, mounts,
smith trips, and handing loot to anyone.

**The captain stands in for the employer.** The companion code follows and protects an employer,
which can be any creature, not only a player. Each band has a **captain**, an NPC fighter who:
- walks the band's patrol, from spawner to spawner on its dungeon level
- picks fights with the monsters he meets
- calls the retreat when the band is outmatched. The companions already say "Say the word and we
  fall back!"; the captain is the one who says the word.

The other members (a warrior, a cut-throat and a mage; at first a bard) are companions in **band mode**, with the captain as
their employer. They follow him in formation, guard him, heal him and fall back with him.

## Rules

- **Players can't harm bands.** Bands are innocent, and Trammel's rules forbid attacking innocents.
  Only monsters can bring a band down.
- **No kill stealing.** A band never picks a monster that a player is fighting or is being fought
  by. If a player joins in on a band's foe, the band steps back and gives it up ("All yours,
  friend.").
- **Their kills are theirs.** Trammel already locks a monster's corpse to those who fought it for two
  minutes. A band member walks over and "loots" it: the items are deleted, not kept, so nothing builds
  up in the save. If the band is wiped out before collecting, the corpses open up to anyone after
  those two minutes.
- **A fallen band can be looted:** a magic item or two and a small amount of gold, made at the moment
  of death. Their worn gear stays on the body but can't be taken.
- **They don't attack pets** or anything else belonging to a player.
- **Their kit never wears out** (weapons, armour, shields, clothing), since a band has no smith in the
  dungeon. Only band members: hired companions' gear wears as usual.

## Long, even fights

- Blows bend towards an even fight, using the companions' own read of it (enemy strength, weighted by
  how hard they hit, over the band's). Against far weaker foes the band's blows are weakened, down to
  30% (`bands.minDamageDealtScale`), so a pushover becomes a scrap. Against far stronger foes
  monsters' blows can be softened (`bands.minDamageTakenScale`), but by default (1.0) they land
  in full (at 0.8 a level-18 band beat five ogre lords unhurt). Realism means
  some fights are won and some lost, and a hopeless one is lost or run from. Between equals nothing
  changes. (A first version halved damage both ways; a level-10 band beat four ogre lords.)
- Bands take on what they can handle, heal each other and pull back when hurt, so wipe-outs are rare.
- Band strength follows depth: novices on the upper levels of Despise, veterans deep in Fire and
  Destard.

## Only alive when watched

ModernUO puts creatures to sleep when no player is near, and bands sleep with them. A battle nobody
can see changes nothing, so this costs nothing and is exactly when it matters. Between visits a band
keeps a cheap record: kills, gold won, members lost.

## Talk (the main event)

Bands mostly exist to be seen and heard:
- **between members:** teasing, old stories, arguing over the route
- **in a fight:** insults at monsters, encouragement, "Heal me!", "On your left!", "Fall back!"
- **after a fight:** relief, bragging, mourning, grumbling about the loot
- **to passing players:** greetings, warnings ("Mind the lich past the bridge"), a sharp word if you
  stand in their way

The companions' lines about monsters and places can be reused.

### As built (stage 2)

`Engines/Bands/BandVoice.cs` runs each band's talk from the captain's AI, so it costs nothing
unless a player is near. Lines live in `BandSpeech.cs` (single lines, fight calls, insults by kind of
foe) and `BandSpeech.Scenes.cs` (conversations of two to four lines, said a few seconds apart).
- **Out of a fight**, every 20-40 seconds while a player is within 18 tiles: a conversation
  (banter or an old story) or a single remark. Route arguments when setting off, rest talk when
  stopping to heal, "{name}! Keep up!" for stragglers, "Out of the way!" for a player blocking them.
- **In a fight**, every 5-9 seconds: an insult at the foe, a call ("On your left!", "Stand clear!")
  or a cheer for a bandmate, on top of the companions' own battle cries, kill remarks and calls.
- **After a fight**: a conversation fitted to it: easy win, hard win, a notable kill (fame 10000+),
  a retreat, grumbling about the loot, or a member back from the dead.
- **Players** coming within 10 tiles are greeted (at most once every 10 minutes each), sometimes
  warned of the worst thing near them ("Mind the lich to the north-east"). Ghosts get sympathy.
- **Talking to the band**: the captain answers a player within 4 tiles, or one who names them,
  "captain" or "band": hail, who are you, news (the band's tally since it mustered), danger, hire,
  thanks, help, trade, farewell. Mid-fight it's "Not now, friend!".
- Band members no longer say a hired companion's lines (wages, towns, "thank you, {owner}" after a
  fight); `BandSpeech.ForMember` drops or replaces them.

## Stages

1. **One band on one level** (Despise level 1). A GM places a band marker; the captain and three
   companions in band mode appear, patrol, fight at reduced damage, retreat, and absorb their kills.
   No new speech yet.
2. **The band voice.** Banter, fight calls, insults, after-fight talk, lines for passing players.
3. **Spread out.** A band on every dungeon level, stronger with depth; loot on death; wipe-out and a
   new band arriving later; town crier news ("No word from the band that went into Destard").

### As built so far (stage 3)

- `[GenBands` (Developer) removes every band marker, moved or hand-placed ones included, then places
  the markers listed in `Engines/Bands/BandGenerator.cs`. Despise: level 1 (lizardmen) level 3; level 2 (ettins, earth elementals)
  level 10; level 3 upper (trolls, ogres, ogre lord) level 12; level 3 lower (ettins, cyclops, acid
  elemental) level 15. (First tried at 18 and 22: the level-18 band beat five ogre lords with no
  one falling.)
- Covetous: entrance level (harpies, gazers, corpsers) level 5; southern caves (giant and dread
  spiders, elder gazer) level 11; undead halls (lich, bone knights, mummies) level 13. Its dragon's
  nook and a mummy pocket are too small to patrol. Shame: level 1 (earth elementals, scorpions) 8;
  level 2 (air and dull copper elementals) 10; level 3 (fire and poison elementals, evil mages) 16;
  level 4 (blood and acid elementals, evil mage lords) 18. (First tried at 13 and 15: overrun by packs of casters that hit like ogre lords.)
  Levels were found with an offline walk survey of the map files, which agreed with Despise's known
  levels: Covetous is all one floor height, its levels cut off by rock. Shame 3 and 4 went up to
  16 and 18: packs of casters that hit like ogre lords overran 13 and 15.
- Deceit: level 1 (skeletons, zombies, mummies) 6; level 2 (wraiths, bone knights, bone magi) 9;
  level 3 (liches, poison elementals) 14; level 4 (liches, a lich lord, silver serpents) 16. Level
  1 runs from a pit 50 below up to the main floor, so its marker stands halfway down the ramp: a
  mapped level takes in spawners as far above and below the marker as the map reaches (25), not
  only the 20 used before mapping.
- `[GenBands` checks each marker spot can be stood on, and if not moves it to the nearest place
  within 5 tiles that can, with a warning in the log: Deceit level 3's first spot, on a poison
  elemental spawner, was in a pond, and its band mustered in the water and never got out.
- Destard: upper halls (packs of a dragon, two drakes and a wyvern; giant serpents, water
  elementals) 21; lower halls, 40 below (the same dragon packs, nothing else) 23. (First tried at
  17 and 19, then with weapons of power too: battered, by several packs at once.) The shadow wyrms'
  nook and the ancient wyrm's lair are left to players. Fire: west halls (evil mages and lords,
  hell hound packs, daemons, efreets, a lich lord) 16; east halls (fire elementals, lava serpents
  and lizards, efreets, and a nest of liches and bone mages) 17.
- Wrong is a Juka stronghold on this shard: packs of 5 to 9 Juka lords, mages and warriors, and
  golems. West halls 16, east halls 17.
- Every band carries magic weapons, graded by its level (to 6 ruin, to 11 might, to 16 force,
  above that power; each weapon rolls one grade either side). Deceit 3 and 4 carry weapons of power: the poison elemental packs still win more often than
  not, and that is left as it is, a hard place.
- Hythloth: four levels side by side, joined by teleporters, each with floors stacked at 0, 22 and
  44. Level 1 (imps, hell hounds, gargoyles) 10; level 2 (gargoyles, daemons, gazers) 14; level 3
  (daemons, a balron, gazers) 17 and level 4 (gargoyles, daemons, a balron) 18, both with weapons
  of power. The elder gazer's nook off level 3 is left to players. First guesses.
- Ice: the great cave (frost trolls, ice and snow elementals, ice serpents, arctic ogre lords, a
  white wyrm) 16; the ratmen's lair, off it by teleporter (24 ratmen, archers and mages) 12. The
  ice fiends' nook is left to players. First guesses.
- A band patrols only spawners within 20 of its marker's height: Despise's levels overlap on the map.
- Supplies are topped up only after a minute with no fight (`bands.restockCalm`), so a long fight or
  a run of them can drain potions, bandages and reagents.
- **Level map.** The pathfinder only plans short walks, and on a wide level most spawners lie
  further apart than that, so bands paced up and down one passage. Now each band explores its level
  from its marker (100 tiles per captain think, while a player is near; `BandLevelMap.cs`), keeping
  the walkable tiles as a tree. Long walks follow the tree in hops of 8 tiles, stops the band can't
  reach are dropped, and the server log notes each band's map ("mapped its level: N tiles, M stops
  in reach"), or warns if the marker found almost no floor.
- **The sweep.** Bands used to pick a random spawner on their level and walk there along the level
  map's tree, so after a fight they often headed back the way they came, walked loops the long way
  round, and never looked into empty side rooms. Now the mapped level is cut into 10-by-10 patches,
  each with a goal: its spawner if it has one, else its farthest corner from the marker, so dead
  ends and nooks count. The captain heads for the nearest patch not yet swept (any within 3 steps of
  the nearest, at random), and a patch is swept once he comes within 5 tiles of its goal. Walks
  follow the true shortest way across the map, every step taken while mapping having been kept.
  He lingers at spawners and only glances into nooks. A goal he gives up on is left out of that
  sweep. With every patch swept, a new sweep starts from where he stands.
- **Silver.** Every band weapon is silver (double damage to undead): the undead halls were a slog.
  The kit is impervious and never lootable, so the silver stays with the band.
- **Escape.** A retreat used to be a blind run away from the nearest monster for 8 seconds; a
  Destard captain ran himself into a corner at the exit. Now the captain runs for the nearest way
  off his level (a plain teleporter on the mapped level that leads off it), by the shortest way.
  There the whole band, ghosts too, steps out. Monsters don't follow. After a 20-second breather
  the dead are raised and everyone healed and restocked; after `bands.escapeRest` (2 minutes) in
  all, they go back in the way they came and carry on. Cut off on the way, the captain runs blind
  as before. Like a player party: out, rez, heal, back in. A band found off its level for any other
  reason (a restart while it was out) is brought back to camp.
  A level with no teleporter out (Destard's lower halls: its only way out is up the long stair and
  through the upper halls) uses its stairs instead: mapping notes every step that leaves the
  level's height, and the band follows each such stair ten steps on to a resting place past it.
  Stairs count only where there's no teleporter, so the upper halls' band still leaves by the
  entrance rather than fleeing down into the lower halls. A stair that comes up within 45 tiles of
  a teleporter out leads on through it, so Destard's lower band leaves the dungeon too, rather than
  resting in the entrance hall where dragons wander. Coming back, it walks down the stair it fled up.
- **Magic weapons.** A band marker has a weapon grade (`WeaponGrade`, saved): when the band
  musters, every weapon rolls its damage and accuracy a step either side of it, so a band of power
  carries a mix of force, power and vanquishing blades. Destard's bands are of power: dragon packs
  stomped them on plain steel. Every other band keeps plain (silver) steel.
- **The cut-throat replaces the bard.** Bands kept winning every fight, ogre lords and cyclops
  included, and a bard's provocation (turning monsters on each other) looked to be why. A band's
  third member is now a cut-throat (`CompanionCutthroat`): a fencer in leathers with bandages and no
  instrument, so no songs, in the bard's place in the party. A loud braggart: the bard's lines in the
  conversations, fight calls and trade talk were rewritten to boast instead of sing. Hired bards are
  unchanged; the guild never hires out a cut-throat.
- **Town crier news.** Bands make the shard's town news (`BandNews.cs` into `TownNews`), so criers
  proclaim it and townsfolk gossip about it: a band setting out ("A band of adventurers, led by
  {captain}, hath gone down into Despise"), a band lost when its captain falls ("No word from the
  band that went into Despise"), and a band's great kill (fame 10000+, at most once per band every
  `bands.killNewsCooldown`, 3 hours). A fallen captain is now noticed before the game deletes him;
  before, the band never heard, so the next band mustered at once instead of after
  `bands.respawnDelay`, and the rest weren't sent home.
- **A lone captain falls back.** With every member fallen, the captain picks no fights and walks
  back to the marker, defending himself on the way. At the marker the band's dead are raised as soon
  as no fight is on (elsewhere they wait `bands.ghostPatience`). A foe that is dead, gone or more
  than 16 tiles off no longer counts as a fight.
