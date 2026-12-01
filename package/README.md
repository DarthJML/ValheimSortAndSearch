# Sort & Search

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
- **Custom Theme Studio & Keyboard RGB:** Click **`Theme`** right inside the Search tab to open the in-game Base Theme Studio — pick any color swatch, switch between **`Solid`**, **`Pulse`** (breathing), **`Rainbow`** (RGB wave), and **`Aurora`** (Northern Lights), set speed (`Slow / Med / Fast`), and hit **`Sync All`** to style Sort & Search, Cybercrate, and AutoTorch together in one click (no config file editing needed).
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
| `Visual.CyberEffect` | `Pulse` | Animation mode: `Solid`, `Pulse` (breathing), `Rainbow` (RGB), or `Aurora` (Northern Lights). Client-only, applies live. |
| `Visual.CyberSpeed` | `1` | Animation speed multiplier (`0.2`–`3.0`). Client-only. |

---

## Pairs Well With
All three mods share the same optional color presets so you can theme your whole base:
- **[Robotic Inbox: Cybercrate Edition](https://thunderstore.io/c/valheim/p/DarthJML/RoboticInbox/)** ([source](https://github.com/DarthJML/ValheimRoboticInbox)) — inspired by **Jonathan Robertson (Kanaverum)**'s *7 Days to Die* Robotic Inbox; dumps and auto-sorts your loot into nearby chests and collects ground drops.
- **[AutoTorch](https://thunderstore.io/c/valheim/p/DarthJML/AutoTorch/)** ([source](https://github.com/DarthJML/ValheimAutoTorch)) — keeps all your torches, sconces, braziers, and hearths fuelled from chests, with optional matching flame colors.
