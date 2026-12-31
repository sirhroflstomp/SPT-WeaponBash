# WeaponBash

A client mod for SPT Tarkov (BepInEx) that turns the Melee Attack key into a proper weapon bash while you are holding a gun, and adds a sprint charge on top.

No melee weapon needed. Press the melee key and you shove the gun into whatever is in front of you.

## What it does

**Weapon bash**
- Pistol whip or buttstroke depending on the gun, with a barrel prod for low ergonomics machine guns. Small, ergonomic guns hit harder and swing faster than heavy ones. Pistols are swung one-handed from overhead.
- Your arms move with the gun, and the bash has a swing sound and proper hit effects.
- It breaks glass and sets off other things that react to a hit, and walls and props show an impact effect.
- No two swings look quite the same.
- It always stays weaker than a real melee weapon, and costs a little arm stamina. With none left you can only swing slowly and weakly.
- It works while standing and walking. While running, the melee key waits until you have run far enough to charge.
- Your character grunts with each swing. This can be turned off.
- Each hit takes a random little off your gun's durability. This can be turned off or tuned.

**Doors**
- Stand still at a shut or locked door that can be breached and press the melee key to kick it.

**Sprint charge**
- Bash after a good sprint and you lunge forward and hit harder. How much you carry decides how hard it hits (heavier) and how far it goes (lighter). It takes more arm stamina than a bash.
- A faint white flash shows when your sprint reaches full momentum. It can be turned off or faded in the F12 menu.
- Running into an enemy during a charge deals the charge damage to them.
- A charge at full strength (5 seconds of sprinting by default) gives the enemy a panic attack, which jams the weapon in their hands. Bots clear the jam themselves after a few seconds.
- Charge into a shut door and you kick it open, carry on a little further, and hit anyone standing close behind it. A locked door shakes and holds, unless you allow strong charges to burst it open.
- The charge holds the gun square across the target, like a barge, out to the right so the side of the gun leads. The barge itself is the hit: it damages whoever it runs into and nothing swings at the end. With a bayonet the gun is raised, rolled nearly onto its side and thrust forward towards the middle of the screen, and the charge is the hit.
- Grenades punch: with a grenade in hand the melee key throws a punch (and a sprint charge is a fist-first barge) instead of the quick knife swap.
- Guns no more than 2 cells long (as they sit in your inventory, so a folded or removed stock counts, and the barrel counts but muzzle attachments do not) use the one-handed pistol whip.
- Anyone hit by a door breach, charge or standing kick, is concussed as well as hurt.
- With a knife or other melee weapon in hand, the melee key swings it as normal, and after a sprint it charges with a stab.

**Bayonets (FIX BAYONETS!)**
- With a bayonet fixed to the gun in your hands, the melee key does a barrel prod with the bayonet instead of a bash, based on the bayonet's own stab damage. FIX BAYONETS' own stab button does the same prod.
- A sprint charge with a bayonet is a bayonet charge: the prod is driven further and the damage is raised (three times by default, stabs included).
- FIX BAYONETS is optional. This is a patch that switches on only when that mod is installed. Without it nothing changes.

**Arms must be free**
- No bash or charge while you are reloading, inspecting or checking a weapon, swapping weapons, using a door, looting, planting, climbing or on a mounted turret. With the sprint charge off, not while running either. This can be turned off.

## Installing

1. Download `sirhroflstomp-WeaponBash-<version>.zip` from the latest release (or from the SP-Tarkov Forge).
2. Extract it into your SPT folder, so that `sirhroflstomp-WeaponBash.dll` ends up in `BepInEx/plugins/`.

To build it yourself instead, see below.

This version needs SPT 5.0. For SPT 4.1.x use WeaponBash 1.13.0. The mod finds most of what it needs in the game by name, so a game update is less likely to break it, but check it again after each game update.

The first time you press your melee key while standing still, the mod learns which key it is. That is what lets the bash work while moving. If it can't work it out, set `Fallback bash key` in the config.

## Settings

Everything is in the BepInEx config menu (F12, or `BepInEx/config/com.sirhroflstomp.weaponbash.cfg`), grouped into:

1. **Features**: on/off, door kicks, arms must be free, swing grunt.
2. **Quick melee bash**: base damage, speed and stamina, the bonuses for handiness, and ergonomics vs weight.
3. **Sprint charge**: run-up, midair, damage, distance, stamina, cooldown, the momentum flash and panic attacks.
4. **Animations**: pistol whip, animation variance, and where the gun is held during a charge.
5. **Doors**: opening doors and locked doors, and damage to people behind them.
6. **Bayonet**: detection, damage bonus and extra reach.
7. **Debug**: the fallback bash key.

## Building

You need the .NET 10 SDK and an SPT 5.0 folder that has been launched once. `build.ps1 -GameDir "C:\Path\To\SPT5"` builds and saves the output to `build.log`.

```
dotnet build -c Release /p:GameDir="C:\Path\To\SPT"
```

You can also set an `SPT_DIR` environment variable, or put the path in a `WeaponBash.csproj.user` file (git ignores it). After a successful build the DLL is copied into `BepInEx/plugins` in that folder. The source is in `src/`.

To make the release archive, run `tools\package.ps1 -GameDir "C:\Path\To\SPT"`. See [RELEASING.md](RELEASING.md).

## Compatibility

- It hooks the game's quick-melee input, so it replaces the usual knife swap while you hold a gun.
- It does not change the damage of any melee weapon, so it sits happily next to mods that do.
- [FIX BAYONETS!](https://github.com/DR-Butov/FIX-BAYONETS-) (optional): a bayonet is found by its `mod_bayonet` slot, so no reference to that mod is needed. Its stab key (Mouse4 by default) is taken over by the bayonet prod, so that mod's own thrust no longer plays. Without it installed, none of this is active.

## Known limits

- The trigger is not locked during the bash, so holding fire while bashing can still shoot.
- A bot that has no gun in its hands can't be jammed.

## Credits

The bayonet patch works with [FIX BAYONETS!](https://github.com/DR-Butov/FIX-BAYONETS-) by DR-Butov. WeaponBash does not include any of its code.

## License

MIT. See [LICENSE](LICENSE).
