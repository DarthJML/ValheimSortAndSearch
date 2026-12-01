# Sort & Search for Valheim

[![Thunderstore](https://img.shields.io/thunderstore/v/DarthJML/SortAndSearch?label=Thunderstore)](https://thunderstore.io/c/valheim/p/DarthJML/SortAndSearch/)

- **Download:** search **SortAndSearch** in r2modman / Thunderstore Mod Manager, or open [Thunderstore](https://thunderstore.io/c/valheim/p/DarthJML/SortAndSearch/)
- **Manual install:** download the zip from [Releases](https://github.com/DarthJML/ValheimSortAndSearch/releases/latest) and put `SortAndSearch.dll` in `BepInEx/plugins/`.

**Find anything in a huge base in two seconds — and stop scrolling through messy crafting lists.**

- **Source & Releases (MIT):** [GitHub](https://github.com/DarthJML/ValheimSortAndSearch)

Built by **DarthJML** as the third piece of the **Viking Base-Automation Suite**, designed to pair seamlessly with **Robotic Inbox: Cybercrate Edition** (inspired by **Jonathan Robertson / Kanaverum**'s *7 Days to Die* Robotic Inbox) and **AutoTorch**.

When your Cybercrate auto-sorts all your food, ingots, and arrows across 40 chests, **Sort & Search** lets you find any item across your entire base and pull it straight back into your **Bag** or into your open **Cybercrate / chest** — without breaking your Cybercrate chest assignments.

---

## Features

### 1. Base-Wide Chest Search & One-Click Pull
- **Native Search tab:** Select **Search** next to **Craft / Upgrade**, or toggle it with `F6` while your inventory is open. Opening a **Robotic Inbox (Cybercrate)** selects Search automatically by default. Search shows nearby items with their total stock, chest count, and nearest distance.
- **Pull to Bag or open storage:**
  - Click **Bag** to pull straight into your inventory.
  - Click **Crate** or **Chest** to pull straight into the container you have open.
  - **Click** = 1 stack · **Shift+Click** = 1 item · **Ctrl+Click** = all available.
- **Keep 1 for Cybercrate:** Defaults to leaving `1` of each item in its home chest so **Robotic Inbox** keeps knowing where to sort future loot. Toggle it live with one checkbox whenever you want to take the very last item.
- **Quick Tabs & Ping Beacon:** One-click tabs (**All | Food | Gear | Mats | Ammo**) plus a **`Ping`** button that lights up the chest(s) holding that item with a glowing beacon for 8 seconds.
- **Custom Theme Color:** `Visual.CyberColor` tints the Search tab glow, highlights, and Ping beams (`Cyan`, `Gold`, `Green`, `Purple`, `Red`, `Blue`, `Orange`, `Pink`, `White`, or any `#RRGGBB` hex code) to match Robotic Inbox and AutoTorch.
- **Multiplayer safeguards:** No custom pieces or custom RPCs. Skips tombstones, chests you can’t access, open source chests, and source chests owned by another peer. *(Tested solo so far.)*

### 2. Smart Sorted Recipes & Live Crafting Filter
- **Smart Sort (default):**
  - Groups **Foods** automatically by **Health (`[HP]`)**, **Stamina (`[ST]`)**, **Eitr (`[EI]`)**, **Balanced (`[BAL]`)**, and **Meads (`[MEAD]`)** — highest stats first!
  - Groups **Weapons, Shields, Armor sets (by material tier), Ammo, Tools, and Materials** cleanly.
  - One-click cycle between **Smart**, **Health**, **Stamina**, **Eitr**, **Name**, and **Vanilla**, plus a **Craftable First** toggle.
- **Live Recipe Search:** Filter any Workbench, Forge, Cauldron, Black Forge, or Galdr Table by item name, food type (`health`, `stamina`, `eitr`, `mead`), or **ingredient name** (type `iron` to see everything crafted with Iron).

---

## Config (`BepInEx/config/com.darthjml.sortandsearch.cfg`)

| Setting | Default | What it does |
|---|---|---|
| `Recipes.SortMode` | `Smart` | `Smart`, `Health`, `Stamina`, `Eitr`, `Name`, or `Vanilla` |
| `Recipes.CraftableFirst` | `true` | Keep craftable recipes at the top |
| `Recipes.ShowFoodBadges` | `true` | Color-coded `[HP]` / `[ST]` / `[EI]` tags on food recipes |
| `BaseSearch.Radius` | `32` | Scan radius in meters (1 floor tile = 2 m; up to 64 m) |
| `BaseSearch.Availability` | `AllChestsAndInventory` | `AllChestsAndInventory`, `CrateOnly`, `AllChestsOnly`, or `InventoryOnly` |
| `BaseSearch.AutoOpenOnCybercrate` | `true` | Select the Search tab when opening a Robotic Inbox (Cybercrate) |
| `BaseSearch.KeepInChest` | `1` | Leave at least N items in each source chest for Cybercrate sorting |
| `BaseSearch.ToggleKey` | `F6` | Toggle the Search tab while inventory or a chest is open |
| `Visual.CyberGlowIntensity` | `1` | Rune glow intensity: `0` off, `1` subtle, `2` bright |
| `Visual.CyberColor` | `Cyan` | Theme color for UI glow & Ping beams (`Cyan`, `Gold`, `Green`, `Purple`, `Red`, `Blue`, `Orange`, `Pink`, `White`, or `#RRGGBB`). Client-only, applies live. |

---

## Pairs Well With
All three mods share the same optional color presets so you can theme your whole base:
- **[Robotic Inbox: Cybercrate Edition](https://thunderstore.io/c/valheim/p/DarthJML/RoboticInbox/)** ([source](https://github.com/DarthJML/ValheimRoboticInbox)) — inspired by **Jonathan Robertson (Kanaverum)**'s *7 Days to Die* Robotic Inbox; dumps and auto-sorts your loot into nearby chests and collects ground drops.
- **[AutoTorch](https://thunderstore.io/c/valheim/p/DarthJML/AutoTorch/)** ([source](https://github.com/DarthJML/ValheimAutoTorch)) — keeps all your torches, sconces, braziers, and hearths fuelled from chests, with optional matching flame colors.

## Build from source

Needs the .NET SDK and a Valheim install with BepInEx (r2modman's BepInExPack_Valheim works).

```
dotnet build -c Release -p:ValheimDir="C:/Program Files (x86)/Steam/steamapps/common/Valheim"
```

`BepInExCore` defaults to `$(ValheimDir)/BepInEx/core`; override it with `-p:BepInExCore=...` if your BepInEx lives in an r2modman profile.

## License

MIT. See [LICENSE](LICENSE).
