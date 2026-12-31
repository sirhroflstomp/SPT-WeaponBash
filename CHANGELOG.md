# Changelog

## 2.2.0

Settings
- New F12 menu: Features, Quick melee bash, Sprint charge, Animations, Doors, Bayonet, Debug. Settings start at their defaults.

Bash
- Damage, speed and stamina are a base value plus a bonus for how handy the gun is: 6 to 22 damage, 1.00 s to 0.55 s a swing, 6 to 3 stamina.
- Reach follows the gun's length: 0.5 m at 1 cell to 1.2 m at 6 or more.
- Swings mark walls and props up to 1.3 m away with the game's impact effect.
- The barrel prod is only for machine guns under 40 ergonomics, and bayonet stabs.
- The overhead swing is faster and a little bigger.
- Every animation varies from swing to swing, with a setting for how much.
- "Damage weapon on hit" and "Random weapon damage (%)".

Charge
- Damage is a base plus a bonus for load, 15 to 40, and is also the contact damage.
- Distance depends on load (lighter goes further) and run-up. A gun charge is never less than 1.5 m, and a heavy one is a short, sharp burst.
- The skid depends on load: light loads glide on, heavy ones stop almost at once.
- The charge pushes you directly if the game's controller does not move you.
- The extra lunge through a door depends on load and run-up.
- Charging in midair is an option, off by default.
- "Charge: distance" now moves the gun.

Other
- "Arms must be free" covers reloading, inspecting, checking, swapping, doors, looting, climbing, turrets, and running with the charge switched off.
- Door damage is a base plus a bonus for load, 15 to 45.
- Bot unjam time depends on the bot: about 6 s for Scavs, 2 s for bosses and PMCs, 3.5 s for others.
- Removed the armour penetration setting and the door hit aim punch.
- Less work each frame.

## 2.1.0

Performance
- The mod did work for every bot on the map: the hook that holds you still during the charge slide also ran each time a bot moved. It now sits on the player's own input.
- The full momentum flash and the gun posing only run while there is something to show, and the per-frame work no longer allocates.

Bash
- Shotguns always do the buttstroke, never the barrel shove or the pistol whip.
- Every buttstroke varies slightly.
- With no arm stamina left, the melee key only gives a slow, weak shove, and you cannot charge.
- While running, the melee key does nothing until you have run far enough to charge.
- Your character grunts when you swing. "Swing grunt" turns it off.

Charge
- Every gun is held square across the view, centred by its own length, whatever pose it was sprinting in. Some guns used to go off the screen.
- The gun is held closer, by as much as your field of view and screen shape need to keep your shoulders out of sight. Pistols sit a little lower.
- With a knife or other melee weapon the charge is now a stab, and the weapon stays in view for it.
- A charge uses two and a half times the arm stamina of a bash.

Settings
- "Charge: height" and "Charge: distance" replace "Charge: turn" and "Charge: pivot up the barrel".
- Always on now, with no setting: replacing the game's melee key, watching that key directly, punching with grenades (10 damage), the swing sound, objects reacting to hits, and bots clearing their jams.
- Also gone: the four buttstroke settings, the object hit damage and type, the swing volume and clip name, and the jam type.

## 2.0.0

Port to SPT 5.0 (IL2CPP, BepInEx 6, .NET 10).

- The plugin, patches and references moved to BepInEx 6 and SPTushonka.
- Physics results are read into IL2CPP arrays, and damage is filled in through properties.
- The gun is posed just before rendering instead of at a fixed late update order.
- Bot unjamming and the sound search no longer use coroutines.
- Failures are now logged once instead of being swallowed.
- A faint white flash marks full sprint momentum, with an on/off switch and an opacity setting.
- After a charge you skid to a stop, and a short cooldown passes before the next run-up.
- Charging smashes glass in the way.
- A gun's barrel now counts towards its length, so long-barrelled guns no longer get the overhead pistol whip.

## 1.13.0

Performance and stutter fixes. Nothing about how the mod plays has changed.

- The game's list of types was searched from scratch in seven places, some of them for the first time in the middle of a raid (the first bash, the first hit, the first door kick). It is now built once on a background thread while the game starts, and shared.
- The search for knife swing sounds no longer runs a text pattern over every loaded sound, and it is spread over several frames so it cannot cause a hitch.
- Physics checks (the bash hit, charge contact, doors, breach damage) reuse their buffers instead of allocating a new array every time, and the hit and contact checks only look at the layers the game's own knife uses.
- A charge now checks once, when it starts, whether there is a door anywhere in its path. If not (most charges), it never looks for doors again while it runs. If there is one, the door check runs 25 times a second instead of every frame.
- Sprint tracking and the stab key read are cheaper (changed in 1.7.1 and kept).

## 1.12.0

- No bash, charge or stab while the gun is being reloaded, and the melee key does not swap to a knife then either ("No bash while reloading", on by default).

## 1.11.0

- The bayonet charge sits further to the right of the screen so the shoulder no longer clips through the middle ("Bayonet charge: shift right", 0.15 m).
- Grenades: with a grenade in your hands the melee key punches instead of the game's quick knife swap. It is a quick punch (the rig is drawn back and driven forward) for a fixed damage ("Grenade punch damage", 12), and a sprint charge with a grenade is a fist-first barge where the whole charge is the hit. Switch it off with "Punch with grenades". The quick throw is not affected.

## 1.10.1

- Bayonet charge pose redone: the gun rolls nearly onto its side (70 degrees, "Bayonet charge: roll", negative rolls it the other way) with its tip pointing in towards the middle of the screen, and is thrust further forward as the lunge goes on, instead of tipping down and away. The "tilt" setting is replaced by "roll".

## 1.10.0

- Bayonet charge: no barrel prod at the end any more. It is the same logic as the side-on barge: the gun is held high like a spear, tipped muzzle down and in towards the middle of the screen, and the whole charge is the hit (the bayonet's damage, 2x by default, to everyone it runs into). Settings "Bayonet charge: raise" and "Bayonet charge: tilt". A bayonet bash that is not a charge still thrusts the barrel prod.
- Pistol whip for small guns now goes by length, not cell count: a gun qualifies if it is no more than 2 cells long (setting "Pistol whip for small guns (max length)"), so a 4x1 Uzi no longer qualifies.
- That length leaves out barrel and muzzle attachments: anything in a slot named for a muzzle, suppressor, barrel, brake, flash hider, compensator or extension, counting both its left and right extra size, so modded guns and attachments are caught.

## 1.9.0

- Pistol whip for small guns ignores muzzle devices: anything in a muzzle slot (suppressors, brakes, adapters) is taken off the gun's length before counting cells, so a 2x2 folded gun with a suppressor still qualifies. Barrel swaps still count.
- The side-on barge sits further right: it turns about a point up the barrel and is shifted right, so the side of the gun meets the door instead of the stock ("Charge: pivot up the barrel", "Charge: shift right").
- Without a bayonet the whole barge is the melee hit. The charge's contact damage now includes what the end strike used to do, and there is no strike swing afterwards: the gun just comes back. Bayonet charges still end with the barrel prod.
- Door breaches hit and concuss at the moment the game kicks the door open (a hook on its own KickOpen call), so it lands when the door goes, not when the kick animation starts. This also covers the Breach option in the context menu and the melee key at a door. Kicks made by other characters are ignored.

## 1.8.0

- Bayonet charge: the gun is carried straight ahead for the whole lunge, then the barrel prod plays.
- Charge without a bayonet: still held side-on during the lunge, but it now ends with the gun shoved forward still side-on (pulled back, then driven in) instead of a barrel prod.
- Small guns get the pistol whip: any gun that takes up 4 cells or fewer in your inventory right now (so a folded or removed stock counts) swings one-handed like a pistol. The limit is the "Pistol whip for small guns (cells)" setting, 0 for pistols only.
- Door breaches (a charge through a door and the standing door kick) hit anyone close behind the door and concuss them ("Door concussion (s)" and "Door concussion strength"). The area behind the door is now wider and lower, and only a wall behind the door itself shields them. A standing kick hits when the kick lands.

## 1.7.1

- A charge keeps the gun side-on, square across the door, for the whole lunge (including the extra through a door), and only when the charge ends does it play the barrel shove, which is where the hit lands.
- Less work every frame: sprint tracking no longer uses reflection while you are not sprinting, the bayonet stab key is only read on frames where a key goes down, and the door check no longer builds an array each frame.
- Removed code nothing used (the old bayonet overlap check and an unused door overload). FIX BAYONETS' stab key is now only taken over if the patch that shuts its own stab applied, so the two can never both play.

## 1.7.0

- FIX BAYONETS! compatibility, as an optional patch that does nothing unless that mod is installed:
  - With a bayonet fixed, the melee key does a barrel prod with the bayonet instead of a bash. It uses the bayonet's own stab damage and penetration, reaches a little further, and does not wear the gun.
  - That mod's own stab key is taken over: it starts the same prod, and that mod's own thrust no longer plays.
  - A sprint charge with a bayonet is a bayonet charge: the prod is driven further and the strike and contact damage are multiplied (2x by default).
- The charge's sideways animation now turns the gun square across the door (85 degrees, "Charge: turn") and drives it harder.
- A charge that kicks a door open carries you a little further (0.6 m, "Extra lunge through a door") and hits anyone standing close behind the door (25 damage, "Door damage to people behind").
- No bash, charge or door kick while on a mounted turret (AGS-30, DShK and the other stationary weapons). The game's own handling of the key carries on there.
- New settings section "7. Bayonet and turret compatibility".

## 1.5.0

- Removed all logging and debug code.
- Removed the "Move arms with weapon" option (arms always move) and the grunt options.
- Less constant work: no more hook on every laser beam, and input commands are compared without building text.

## 1.4.0

- The standing door kick runs the door's Breach option directly.
- A charge stops short of shut and locked doors instead of pushing into them.

## 1.3.0

- Machine guns always use the barrel shove.
- Every gun charge uses the side-on stroke.
- The standing door kick looks up the door prompt itself.

## 1.2.0

- Hitting a door jolts the view.
- Bash and charge hits wear the gun.
- Lasers mounted on the gun are found directly on it.

## 1.1.0

- Melee key while standing at a breachable door uses the game's door kick.
- Less stutter: no more scene or sound searches during a swing, and slow lookups are cached or done while loading.
- Rifle buttstroke now leads with the stock, with sliders to adjust it.

## 1.0.0

First release.

- Weapon bash on the melee key while holding a gun, with handiness-based damage and speed, a procedural shove / buttstroke / overhead pistol swing, hit effects, swing sound and grunts.
- Works while walking and sprinting.
- Sprint charge with a lunge, bonus damage, contact damage, panic-attack jams (bots clear them again), door kicks and failed breaches on locked doors.
- Melee weapons swing from the melee key and charge after a sprint.
- Weapon lasers follow the bash.
