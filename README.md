# WeaponBash

A client mod for SPT Tarkov (BepInEx) that turns the Melee Attack key into a proper weapon bash while you are holding a gun, and adds a sprint charge on top.

No melee weapon needed. Press the melee key and you shove the gun into whatever is in front of you.

## What it does

**Weapon bash**
- Pistol whip, barrel shove or buttstroke, depending on the gun. Small, ergonomic guns hit harder and swing faster than heavy ones. Pistols are swung one-handed from overhead.
- Your arms move with the gun, and the bash has a swing sound, a grunt and proper hit effects.
- It breaks glass and sets off other things that react to a hit.
- It always stays weaker than a real melee weapon, and costs a little stamina.
- It works while walking and sprinting.

**Sprint charge**
- Bash after a good sprint and you lunge forward and hit harder. Sprint time and how much you are carrying decide how strong it is.
- Running into an enemy during a charge deals flat damage to them.
- A charge at full strength (5 seconds of sprinting by default) gives the enemy a panic attack, which jams the weapon in their hands. Bots clear the jam themselves after a few seconds.
- Charge into a shut door and you kick it open. A locked door shakes and holds, unless you allow strong charges to burst it open.
- With a knife or other melee weapon in hand, the melee key swings it as normal, and after a sprint it charges too.

## Installing

1. Download the DLL from the latest release, or build it yourself (see below).
2. Put `sirhroflstomp-WeaponBash.dll` in `BepInEx/plugins/`.

You need SPT 4.1.x. The mod finds most of what it needs in the game by name, so a game update is less likely to break it, but it is built and tested against 4.1.

The first time you press your melee key while standing still, the mod learns which key it is. That is what lets the bash work while moving. If it can't work it out, set `Fallback bash key` in the config.

## Settings

Everything is in the BepInEx config menu (or `BepInEx/config/com.sirhroflstomp.weaponbash.cfg`), grouped into:

1. **General**: on/off switch, the melee key.
2. **Damage**: how hard a bash hits, armor penetration, reach, and how much ergonomics matter compared to weight.
3. **Timing**: how long a bash takes, the cooldown and the stamina cost.
4. **Animation**: the shove and swing styles, and whether the arms follow the gun.
5. **Sprint charge**: the charge itself, contact damage, panic attacks, doors and bot jams.
6. **Feedback**: swing sound, grunts and how objects react to hits.

## Building

You need the .NET SDK and a copy of SPT.

```
dotnet build -c Release /p:GameDir="C:\Path\To\SPT"
```

You can also set an `SPT_DIR` environment variable, or put the path in a `WeaponBash.csproj.user` file (git ignores it). After a successful build the DLL is copied into `BepInEx/plugins` in that folder. The source is in `src/`.

## Compatibility

- It hooks the game's quick-melee input, so it replaces the usual knife swap while you hold a gun.
- Weapon lasers (including those changed by BrightLasers) follow the swing.
- It does not change the damage of any melee weapon, so it sits happily next to mods that do.

## Known limits

- The trigger is not locked during the bash, so holding fire while bashing can still shoot.
- A bot that has no gun in its hands can't be jammed.

## License

MIT. See [LICENSE](LICENSE).
