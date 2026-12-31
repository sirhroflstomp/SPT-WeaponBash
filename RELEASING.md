# Releasing

The SP-Tarkov Forge checks every upload. The one that is easy to trip is the version: **the version inside the DLL must be exactly the version you publish on the Forge.** The plugin id (`com.sirhroflstomp.weaponbash`) must not change, or the GUID check fails.

## Each release

1. Pick the new version, for example `1.14.0`, and set it in both places:
   - `src/Plugin.cs`: `public const string Version = "1.14.0";`
   - `WeaponBash.csproj`: `<Version>1.14.0</Version>`
2. Add a `## 1.14.0` section to `CHANGELOG.md` and update `RELEASE_NOTES.md`.
3. Build and pack:
   ```
   .\tools\package.ps1 -GameDir "E:\Games\Tarkov SPT 5.0"
   ```
   It refuses to continue if the version differs between `Plugin.cs`, the project file and the changelog, if the built DLL does not declare the same id, name and version, or if the archive layout is wrong. It writes `release\sirhroflstomp-WeaponBash-1.14.0.zip`.
4. Commit, tag and push:
   ```
   git add -A
   git commit -m "WeaponBash 1.14.0"
   git tag v1.14.0
   git push origin main --tags
   ```
5. On GitHub, create a release from the tag, paste `RELEASE_NOTES.md` as the description and attach the zip from `release\`.
6. On the Forge, publish version `1.14.0` with the download link set to the release asset itself (`https://github.com/sirhroflstomp/SPT-WeaponBash/releases/download/v1.14.0/sirhroflstomp-WeaponBash-1.14.0.zip`), not the release page, so the download check gets the file directly.

## What the Forge checks, and how this repo meets it

| Check | How it is met |
| --- | --- |
| File download | The link is the release asset URL, which serves the zip directly. |
| Archive extraction | A normal zip with forward-slash paths, written by `tools/package.ps1`. |
| GUID match | The id in `[BepInPlugin]` never changes. |
| Version match | `package.ps1` fails unless the DLL declares the version in the project file and changelog. Publish that same version on the Forge. |
| Client mod location | The only file is `BepInEx/plugins/sirhroflstomp-WeaponBash.dll`, and no folder has a version in its name. |
| Server mod location | There is no server mod, so this check is skipped. |
