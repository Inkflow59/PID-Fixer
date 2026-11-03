# PID Fixer — a PKHeX plugin

Fixes the legality error

> *PID+ correlation does not match what was expected for the Encounter's type.*
> (FR: « La corrélation du PID+ ne correspond pas au type de rencontre attendu. »)

for Pokémon of **generations 3 to 9**, then lets you review the changes before anything is written.

Plugin UI languages: **English** and **Français** (Tools → PID Fixer → Options → Language).

## Install

1. Build (`dotnet build -c Release`) or take `PID-Fixer.dll` from `bin/Release/net10.0-windows/`.
2. Copy it into the `plugins` folder next to `PKHeX.exe`.
3. Restart PKHeX. The menu is **Tools → PID Fixer**.

The plugin is compiled against PKHeX.Core **26.10.18** (NuGet). Rebuild it after updating PKHeX
(change the `PKHeX.Core` version in `PID-Fixer.csproj`).

## Use

- **Fix the displayed Pokémon** — works on what is in the editor.
- **Fix the whole save** — analyzes the party and every box.

Both open a review window (PID/EC and IVs before → after, method used). Untick what you don't want,
click **Apply**, or export the report (clipboard / CSV). Nothing is written until you click Apply.
Keep a backup of your save anyway.

### Options

- **Keep the current PID when possible** — the PID is kept and the IVs are derived from the RNG frames
  after it (IVs may change a lot). Off by default: the plugin keeps nature, gender, ability and shininess,
  and looks for the PID/IVs closest to your current IVs.

## How it works

| Case | Strategy |
| --- | --- |
| Gen 3 / 4 wild, static, gifts (methods 1, 2, 4, Unown, BACD) | Exhaustive search of all 2³² RNG seeds for a PID keeping nature/gender/ability/shininess, IVs as close as possible. |
| Gen 3 / 4 eggs | PID kept, IVs nudged until no RNG method matches. |
| Gen 4 Cute Charm, Pokéwalker | PID computed from the nature / gender. |
| Gen 4 Poké Radar chain shiny | PID derived from the 13 chain frames, searched over all seeds. |
| Gen 5–9 and anything else | The encounter PKHeX detected generates a valid PID/EC, IVs, sizes, Tera type, then the result is validated. |

Every candidate is checked with PKHeX's own legality analysis; the result is only offered if the PID error is gone.

## Limits

- Fixed-PID event gifts, Colosseum/XD (CK3/XK3) and Pokémon Channel are not handled (a message names the type).
- If the Pokémon is invalid for another reason (wrong encounter, impossible IVs…), the plugin can't repair it.
- The chain-shiny search takes roughly 10 seconds; PKHeX shows a progress window meanwhile.
