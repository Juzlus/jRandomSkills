# jRandomSkills Panorama HUD (Workshop)

An optional HUD drawn with Panorama (`custom_hud_layout`) instead of the center HTML message:

- skill panel with the skill's icon, name, description, info line and cooldown bar
- skill wheel during freeze time
- curses on you and the end of round damage report, under the radar
- `!skills`: a window with every skill, its icon, color and description, sorted into rarity tabs; `!lang` uses the same window
- menu for skill targets
- skill icons in the kill feed
- particles and models for skills: area effects, player auras, hats, helmet, jetpack, grenades, barricade, grappling hook
- sounds for curses, teleports, a finished cooldown, dash, air jump, grappling hook, rewind, tripwire, jester and thunder
- `!hud`: every player can move the panels

The files must reach the players through a Workshop addon, so you upload them to your own Workshop item.

## Setup

1. Compile the files into your addon (needs the CS2 Workshop Tools, Python 3 and `pip install shapely`):

   ```
   python tools/compile_hud.py <your_addon> [<another_addon>...]
   ```

   Every addon you name gets the same files. If CS2 is not in the default folder, add `--game "<path to Counter-Strike Global Offensive>"`.
   You can also copy the folders in `Content` into `content/csgo_addons/<your_addon>` and build the addon in the Workshop Tools. Then set `KillIcons` to `false`, because only `compile_hud.py` makes the kill feed icons.
2. Upload the addon to the Workshop.
3. Make the server mount the addon so that clients download it, for example with MultiAddonManager.
4. Enable the HUD in `configs/config.json`:

```json
"PanoramaHud": {
  "Enabled": true,
  "Layout": "panorama/layout/custom_game/jrandomskills/skills.xml"
}
```

| Key | Default | Description |
|---|---|---|
| `Enabled` | `false` | Use the Panorama HUD instead of the center HTML HUD. |
| `Layout` | `panorama/layout/custom_game/jrandomskills/skills.xml` | Layout path inside your addon. |
| `Font` | `stratum` | `stratum`, `light`, `cond`, `boldcond`, `mono`, `noto`, `serif` or `notomono`. |
| `FontSize` | `100` | Text size in percent, from `80` to `130` in steps of `5`. |
| `MenuVisibleItems` | `7` | Number of visible menu rows. |
| `KillIcons` | `true` | Show the skill's name and icon in the kill feed and on the death panel. The icon file is `panorama/images/icons/equipment/<skill name>.svg`. Set it to `false` if another plugin reads the weapon name of kills. |
| `SkillEffects` | `true` | Use the particles, models and sounds of this addon. With `false`, or without the addon, skills use standard game effects and sounds, such as the decoy ring. A change needs a map change. |
| `yOffset`, `ySpecOffset`, `xOffset` | `11`, `11`, `0` | Default position of the skill panel in percent, alive and spectating. |

Update the plugin and the Workshop addon together. `simple_skills.*` is the layout of older plugin versions.

## Colors

Skills use the color of their rarity tier, set with `RarityColors` in `config.json`. Panorama cannot take a color from the server, so the CSS has a class for each of 216 colors and the plugin picks the nearest one. You do not need to rebuild anything after changing a color.

## Changing the design

| File | Content |
|---|---|
| `tools/icons.py` | skill, ban and wheel icons |
| `tools/build_hud.py` | layout and styles |
| `tools/hud_editor.py` | the `!hud` editor |
| `tools/build_fx.py` | particles, materials and model files (`--textures` also redraws the textures) |
| `tools/fx_textures.py` | draws the textures, needs `numpy` and `Pillow` |
| `tools/fx_models.py` | builds the models in Blender: `blender --background --factory-startup --python tools/fx_models.py` |
| `tools/compile_hud.py` | compiles `Content` into the addons; `--only effects` or `--only panorama` compiles one part |

`Content` is generated, except the `.wav` files in `sounds` and `soundevents/soundevents_jrandomskills.vsndevts`: edit that file by hand to change how a sound plays. Every `volume` in it must match the table in the plugin's `SkillSounds.cs`, because the plugin sends the volume with each sound. After a change, run the matching `build_*.py`, then `compile_hud.py`. Every new skill needs an icon in `icons.py`.
