# GirlMolotovMod

BepInEx plugin for *Survival Log* — lets the **female college student** (`PlayerSelectId = 2`) craft all three Molotov cocktails.

> **Unofficial mod.** Not affiliated with, endorsed by, or supported by Midnight Workshop or Lilith Games. *Survival Log* has no official modding tools and no Steam Workshop support, and the developer has warned that untrusted third-party files can carry malware. This mod is therefore published as **auditable source code**: read it, build it yourself, or use the binary from this repository's Releases. Do not download it from anywhere else.

## What it does

In the vanilla game the female college student can only craft the ordinary Molotov. The other two tiers are excluded from her role's recipe column, so they never appear in the workbench at all.

| Recipe ID | Item |
|---|---|
| 404 | Inferior Molotov |
| 405 | Ordinary Molotov |
| 406 | Potent Molotov |

The game decides "can this role craft this recipe" in four layers. This mod changes the *result* of each layer — it never constructs game objects and never injects its own data into UI collections.

## Features

- All three tiers become craftable, and they show up with correct names, icons and descriptions
- Icons and descriptions are resolved by the game itself, so nothing can render blank
- Role-scoped: only the configured `PlayerSelectId` is affected, other characters stay untouched
- Fails safe: if a game update renames a target, the mod logs which patch did not apply and leaves the game running untouched

## Requirements

| | |
|---|---|
| Game | *Survival Log*, Windows x64, IL2CPP build, version `1.0.0` — other builds are untested |
| Loader | [BepInEx 6 **IL2CPP** (x64)](https://builds.bepinex.dev/projects/bepinex_be) — BepInEx 5 will **not** work |
| Runtime | .NET 6 (bundled with the BepInEx 6 IL2CPP build) |

## Installation

1. Install **BepInEx 6 IL2CPP x64** into the game folder — the folder that contains `SurvivalLog.exe`. Extract the archive there so you get `BepInEx\`, `winhttp.dll` and `doorstop_config.ini` next to the executable.
2. Launch the game once, then quit. BepInEx generates `BepInEx\interop\`, which IL2CPP plugins require.
3. Copy `GirlMolotovMod.dll` into `BepInEx\plugins\`.
4. Start the game and check `BepInEx\LogOutput.log`. You should see:

   ```
   [Info   :   BepInEx] Loading [Girl Molotov Unlock 1.0.0]
   [Info   :Girl Molotov Unlock] Girl Molotov Unlock v1.0.0 loading...
   [Info   :Girl Molotov Unlock] Patched 7/7 — PlayerSelectId=2 can now craft all three Molotov cocktails.
   ```

5. Optional: edit `BepInEx\config\gzzheng.survival-log.girlmolotov.cfg` **while the game is closed**, then restart.

If the last line instead reads `Patched 5/7, not applied:`, the game has been updated and some target methods changed. The mod still runs with whatever patches did apply.

## Configuration

File: `BepInEx\config\gzzheng.survival-log.girlmolotov.cfg`

| Section | Key | Type | Default | Meaning |
|---|---|---|---|---|
| `General` | `Enable` | bool | `true` | Master switch. `false` = load nothing |
| `General` | `PlayerSelectId` | int | `2` | Role ID of the female college student |
| `General` | `VerboseLog` | bool | `false` | Log every recipe ID as it is added or allowed |

```
[General]

## Master switch. false = apply no patches at all.
# Setting type: Boolean
# Default value: true
Enable = true

## Role ID of the female college student.
# Setting type: Int32
# Default value: 2
PlayerSelectId = 2
```

## Uninstall

Delete `BepInEx\plugins\GirlMolotovMod.dll` and, if you want a clean slate, `BepInEx\config\gzzheng.survival-log.girlmolotov.cfg`. No other files are created.

## Saving

The mod never edits files on disk other than its own config. It only changes in-memory booleans and recipe ID lists, so a save written while it is active is a normal save — the game may record that the recipes are unlocked, and they will stay unlocked if you later remove the mod.

**Back up your saves before the first run.** Unity saves normally live under `%USERPROFILE%\AppData\LocalLow\<developer or game name>\`; the exact folder varies between builds.

## How it works

```
Layer 1  gate        ConfigManager.CanCurrentRoleUnlockThrowableRecipe()   -> true
   │
Layer 2  role column ConfigManager.GetDefenseRoleRecipeColumn(cfg, pid)    ┐ add the missing
                     ConfigManager.GetDefenseUnlockRecipes(cfg)           ┘ sibling IDs
   │
Layer 3  role lock   ConfigManager.GetDefenseRequiredLevelForRecipe(id)    int.MaxValue -> 1
   │
Layer 4  workbench   Reducer_Web_ToolTable.BuildWorkbenchConfigIds(state)  add the missing IDs
                     Reducer_Web_ToolTable.EvalCraftUnlocked(...)         true + clear lockText
                     ToolTableManager.IsProductionCraftUnlocked(p)        true
```

Three details that matter, and that a naive attempt gets wrong:

- **`GetDefenseRequiredLevelForRecipe` returning `int.MaxValue` does not mean "level too low"** — it means "this role can never unlock this recipe". It has to be clamped to `1`.
- **`EvalCraftUnlocked`'s last parameter is `out string lockText`.** Flipping the return value to `true` while leaving the lock text in place still renders as locked in the UI. Both must be changed.
- **`Config_ProductionList` carries no role field** (only `Level`, `show_level`, `craft_level`, `defense_exp`). All role differences come from the per-role columns in `Config_DefenseLv` (`unlock_recipes`, `unlock_recipes_P1..P4`).

### Why not inject recipe objects

An earlier version built its own item objects and pushed them into the workbench list. After a game update the workbench became one long blank list with no icons and no descriptions. The reason is that the current build splits a recipe into two structures:

- `RecipeList` — the recipe itself
- `RecipeStaticList` / `RecipeStaticCache` / `RecipeStaticSig` — its static display information

Home-made objects only land in `RecipeList`; nothing populates the static half, and the front-end renders a blank row when the lookup by key fails. This mod only appends recipe **IDs** to the game's own `List<int>`, so everything downstream is built by the game, and icons and descriptions are looked up by ID and cannot drift.

## Building from source

Requires the [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0).

```
dotnet build -c Release -p:BepInExDir="C:\path\to\your\BepInEx"
```

`BepInExDir` must point at the folder that contains `core\BepInEx.Core.dll`. If you skip it, the project falls back to the `BEPINEX_DIR` environment variable, or to `C:\games\Survival Log\BepInEx`.

Output: `bin\Release\GirlMolotovMod.dll`.

## Repository layout

| Path | Contents |
|---|---|
| `Plugin.cs` | BepInEx entry point, config binding, retry until interop is ready |
| `Patcher.cs` | Patch list and mounting; idempotent, reports each success and failure |
| `Patches.cs` | The seven patch bodies and their helpers |
| `TypeFinder.cs` | Reflection lookup by type and method name; no DummyDll reference |
| `GirlMolotovMod.csproj` | Project file; BepInEx assemblies are referenced, never copied |

Types are located by *type name + method name + parameter count*, never by hard-coded signatures, so a game update at worst means one patch fails to attach rather than silently corrupting data.

## Known limitations

- **Name-based patching.** A game update that renames `ConfigManager`, `Reducer_Web_ToolTable` or `ToolTableManager`, or changes a target's parameter count, makes that patch fail. The mod logs the failure and continues with the rest.
- **Only tested on the female college student.** The other characters craft the Molotovs natively; changing `PlayerSelectId` to them is untested.
- **`GetProductionCraftLockReason` is not patched.** It returns an enum type that cannot be bound by a strongly-typed Harmony postfix without referencing the game's interop assembly, so the lock-reason path is left to `EvalCraftUnlocked`'s `lockText`.
- **Patch conflicts.** Any other mod that patches the same methods will stack with this one; results are unpredictable. Run one at a time when debugging.

## Reporting issues

Open an [issue](https://github.com/gzzheng/survival-log-GirlMolotovMod/issues) and include:

- game build number (Steam → right-click the game → Properties → Installed Files)
- mod version
- the relevant lines from `BepInEx\LogOutput.log`
- your config file contents, and steps to reproduce

## License

**PolyForm Noncommercial License 1.0.0** — see [LICENSE](LICENSE) for the full, binding text.

In plain language:

- ✅ Free to use, modify and redistribute for any **noncommercial** purpose — personal use, study, streaming, videos, modpacks that are themselves free
- ❌ **Selling is not allowed** — neither the mod as a whole nor any modified or derived version, in any form: paid downloads, paid bundles, subscription- or donation-gated distribution, or anything else where money changes hands for the software
- 📄 Redistribution, with or without changes, must keep this licence and the copyright notice, and must point back to this repository
- ⚠️ No warranty of any kind

The summary above is a convenience only. If the two ever disagree, the `LICENSE` file wins.

* * *

*Survival Log and all related assets are the property of Midnight Workshop and Lilith Games. This repository contains no game code, assets or data files.*
