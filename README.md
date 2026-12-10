# Automate (GameHub)

A native GameHub Runtime adaptation of **Automate** for **Stardew Valley 1.6.15** (`steam:413150`), inspired by [Pathoschild's Automate](https://github.com/Pathoschild/StardewMods). Built directly against `GameHub.ModRuntime.IGameHubMod` with **zero SMAPI dependency**.

## Features

- **8-Directional Machine Groups**: Automatically discovers connected groups of chests (regular chests, Big Chests, Junimo Chests, kitchen fridges, Junimo Huts), machines, and optional path/flooring connectors across all locations — including farm buildings and interiors!
- **Output Pull**: Automatically collects finished items (`readyForHarvest && heldObject != null`) into connected chests (respecting stack limits and chest capacity), and cleanly restarts repeating machines (Crystalarium, Tapper / Heavy Tapper, Bee House with flower honey recalculation, Mushroom Log, Worm Bin, Solar Panel, etc.).
- **Input Push**: Feeds idle machines from a unified multi-chest `GroupInventory` via Stardew Valley 1.6's native `performObjectDropInAction` / `autoLoadFrom` pipeline — supporting multi-ingredient recipes across chests (e.g., Furnace & Heavy Furnace ore + coal, Fish Smoker fish + coal, Dehydrator 5x fruit/mushroom, Keg, Preserves Jar, Cheese Press, Mayonnaise Machine, Loom, Oil Maker, Seed Maker, Recycling Machine, Charcoal Kiln, Crystalarium, Bait Maker, Cask, Wood Chipper, Crab Pot, and custom 1.6 `Data/Machines` machines).
- **Visual Overlay (`U`)**: Press `U` (configurable) to render a live green/red world overlay showing connected automated machine groups (green) vs. unlinked machines/chests (red).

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
