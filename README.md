# Automate (GameHub) / 自动化模组

A native GameHub Runtime adaptation of **Automate** for **Stardew Valley 1.6.15** (`steam:413150`), inspired by [Pathoschild's Automate](https://github.com/Pathoschild/StardewMods). Built directly against `GameHub.ModRuntime.IGameHubMod` with **zero SMAPI dependency**.

## 快速上手 / How to Use

> **无需手动开启或召唤！放置即自动生效 / Always active once placed — no summon needed!**
>
> 1. **紧邻摆放**：在熔炉、小桶、罐头瓶、蛋黄酱机、压酪机、木桶、蟹笼等任意机器的**相邻 8 个方向**（上下左右或斜角）放置一个**箱子**（普通箱子、大箱子、祝尼魔箱或冰箱均可），并在箱子内放入原料（例如熔炉需放入矿石 + 煤炭）。
> 2. **铺路串联**：默认开启「地板/小路连接」（`ConnectViaPaths: true`），用任意铺地地板把箱子和多台机器连成一片即可全自动批量加工；多台相邻机器会共享同一组箱子！
> 3. **检查连接状态（`U` 键）**：按键盘 **`U`** 键（触屏可在虚拟按键映射 `U`）开关可视化连接视图——**绿色**表示机器已与箱子连通并处于自动化工作状态，**红色**表示机器尚未连接到箱子。
> 4. **全地图运行**：即使离开小屋、地窖、温室或姜岛，已连接的机器组仍会每秒自动放入原料并收取成品回箱。

## Features / 核心功能

- **8-Directional Machine Groups**: Automatically discovers connected groups of chests (regular chests, Big Chests, Junimo Chests, kitchen fridges, Junimo Huts), machines, and optional path/flooring connectors across all locations — including farm buildings and interiors!
- **Output Pull**: Automatically collects finished items (`readyForHarvest && heldObject != null`) into connected chests (respecting stack limits and chest capacity), and cleanly restarts repeating machines (Crystalarium, Tapper / Heavy Tapper, Bee House with flower honey recalculation, Mushroom Log, Worm Bin, Solar Panel, etc.).
- **Input Push**: Feeds idle machines from a unified multi-chest `GroupInventory` via Stardew Valley 1.6's native `performObjectDropInAction` / `autoLoadFrom` pipeline — supporting multi-ingredient recipes across chests (e.g., Furnace & Heavy Furnace ore + coal, Fish Smoker fish + coal, Dehydrator 5x fruit/mushroom, Keg, Preserves Jar, Cheese Press, Mayonnaise Machine, Loom, Oil Maker, Seed Maker, Recycling Machine, Charcoal Kiln, Crystalarium, Bait Maker, Cask, Wood Chipper, Crab Pot, and custom 1.6 `Data/Machines` machines).
- **Visual Overlay (`U`)**: Press `U` (configurable) to render a live green/red world overlay showing connected automated machine groups (green) vs. unlinked machines/chests (red), with automatic Simplified Chinese HUD labels when Stardew Valley runs in Chinese (`i18n/zh.json`).

## Configuration (`config.json`)

| Key | Default | Description |
| :--- | :--- | :--- |
| `AutomationIntervalTicks` | `60` | Ticks between automation cycles (`60` = once per second). |
| `OverlayKey` | `"U"` | Button to toggle the green/red group overlay (`GameHub.ModRuntime.GhButton`). |
| `ConnectViaPaths` | `true` | Allow paths/flooring tiles to link chests and machines. |
| `EnableInAllLocations` | `true` | Automate all locations including sheds, barns, coops, cellar, and island. |
| `AutomateShippingBins` | `false` | Allow Mini-Shipping Bins as output-only targets. |
| `ConnectJunimoHuts` | `true` | Treat Junimo Huts as connected chests. |
| `OnlyHarvestIridiumCasks` | `true` | Wait for Iridium quality before pulling from Casks. |
| `ConnectorFloorIds` | `[]` | Optional list of specific flooring IDs to act as connectors (empty = all floors). |

## Build

```powershell
dotnet build src/Automate.csproj -c Release -m
```

Outputs `Automate.ghmod.dll` at the package root.

## License

MIT License. See [LICENSE](LICENSE).
