using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace GameHub.Stardew.Automate;

internal enum TileNodeKind
{
    Chest,
    OutputOnlyChest,
    Machine,
    Connector
}

internal readonly struct TileNode
{
    public TileNodeKind Kind { get; init; }
    public Chest? Chest { get; init; }
    public SObject? Machine { get; init; }
}

/// <summary>
/// A connected component of chests, machines, and path connectors discovered via 8-directional flood-fill.
/// </summary>
internal sealed class MachineGroup
{
    public GameLocation Location { get; }
    public HashSet<Point> AllTiles { get; } = new();
    public List<Point> ChestTiles { get; } = new();
    public List<Point> MachineTiles { get; } = new();
    public HashSet<Point> ConnectorTiles { get; } = new();

    public List<Chest> InputChests { get; } = new();
    public List<Chest> OutputChests { get; } = new();
    public List<(Point Tile, SObject Machine)> Machines { get; } = new();

    public bool IsAutomated => OutputChests.Count > 0 && Machines.Count > 0;

    public MachineGroup(GameLocation location)
    {
        Location = location;
    }
}

/// <summary>
/// Scans a <see cref="GameLocation"/> and groups adjacent chests, machines, and connectors
/// using 8-directional flood-fill.
/// </summary>
internal static class MachineGroupScanner
{
    private const string AutoGrabberQid = "(BC)165";

    private static readonly Point[] EightDirections =
    {
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1,  0),             new(1,  0),
        new(-1,  1), new(0,  1), new(1,  1)
    };

    public static List<MachineGroup> ScanLocation(GameLocation location, AutomateConfig config)
    {
        var nodes = new Dictionary<Point, TileNode>();

        // 1. Collect chests and machines from location.Objects.
        foreach (KeyValuePair<Vector2, SObject> pair in location.Objects.Pairs)
        {
            Point tile = new((int)pair.Key.X, (int)pair.Key.Y);
            SObject obj = pair.Value;
            if (obj == null)
                continue;

            if (obj is Chest chest && chest.playerChest.Value)
            {
                if (chest.SpecialChestType == Chest.SpecialChestTypes.AutoLoader
                    || chest.SpecialChestType == Chest.SpecialChestTypes.Enricher)
                    continue;

                if (chest.SpecialChestType == Chest.SpecialChestTypes.MiniShippingBin)
                {
                    if (config.AutomateShippingBins)
                    {
                        nodes[tile] = new TileNode { Kind = TileNodeKind.OutputOnlyChest, Chest = chest };
                    }
                    continue;
                }

                nodes[tile] = new TileNode { Kind = TileNodeKind.Chest, Chest = chest };
                continue;
            }

            if (IsAutomatableMachine(obj))
            {
                nodes[tile] = new TileNode { Kind = TileNodeKind.Machine, Machine = obj };
            }
        }

        // 2. Include FarmHouse / IslandFarmHouse kitchen fridge as a connected chest.
        if (location is FarmHouse farmHouse && farmHouse.fridge.Value != null && farmHouse.fridgePosition != Point.Zero)
        {
            nodes.TryAdd(farmHouse.fridgePosition, new TileNode
            {
                Kind = TileNodeKind.Chest,
                Chest = farmHouse.fridge.Value
            });
        }
        else if (location is IslandFarmHouse islandHouse && islandHouse.fridge.Value != null && islandHouse.fridgePosition != Point.Zero)
        {
            nodes.TryAdd(islandHouse.fridgePosition, new TileNode
            {
                Kind = TileNodeKind.Chest,
                Chest = islandHouse.fridge.Value
            });
        }

        // 3. Include Junimo Hut output chests across building footprint tiles.
        if (config.ConnectJunimoHuts && location.buildings != null)
        {
            for (int i = 0; i < location.buildings.Count; i++)
            {
                if (location.buildings[i] is JunimoHut hut && hut.GetOutputChest() is { } hutChest)
                {
                    int startX = hut.tileX.Value;
                    int startY = hut.tileY.Value;
                    int width = Math.Max(1, hut.tilesWide.Value);
                    int height = Math.Max(1, hut.tilesHigh.Value);

                    for (int x = startX; x < startX + width; x++)
                    {
                        for (int y = startY; y < startY + height; y++)
                        {
                            nodes.TryAdd(new Point(x, y), new TileNode
                            {
                                Kind = TileNodeKind.Chest,
                                Chest = hutChest
                            });
                        }
                    }
                }
            }
        }

        // 4. Collect path/flooring connector tiles if enabled.
        if (config.ConnectViaPaths)
        {
            HashSet<string>? allowedFloorIds = config.ConnectorFloorIds is { Count: > 0 }
                ? new HashSet<string>(config.ConnectorFloorIds, StringComparer.OrdinalIgnoreCase)
                : null;

            foreach (KeyValuePair<Vector2, TerrainFeature> pair in location.terrainFeatures.Pairs)
            {
                if (pair.Value is not Flooring floor)
                    continue;

                if (allowedFloorIds != null && !allowedFloorIds.Contains(floor.whichFloor.Value))
                    continue;

                Point tile = new((int)pair.Key.X, (int)pair.Key.Y);
                nodes.TryAdd(tile, new TileNode { Kind = TileNodeKind.Connector });
            }
        }

        // 5. Run 8-directional BFS flood-fill to assemble connected groups.
        var visited = new HashSet<Point>();
        var groups = new List<MachineGroup>();
        var queue = new Queue<Point>();

        foreach (KeyValuePair<Point, TileNode> entry in nodes)
        {
            Point start = entry.Key;
            if (visited.Contains(start))
                continue;

            // Only seed groups from chests or machines (ignore isolated patches of plain flooring).
            if (entry.Value.Kind == TileNodeKind.Connector)
                continue;

            var group = new MachineGroup(location);
            var seenChests = new HashSet<Chest>();

            visited.Add(start);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                Point current = queue.Dequeue();
                TileNode node = nodes[current];
                group.AllTiles.Add(current);

                switch (node.Kind)
                {
                    case TileNodeKind.Chest:
                        group.ChestTiles.Add(current);
                        if (node.Chest != null && seenChests.Add(node.Chest))
                        {
                            group.InputChests.Add(node.Chest);
                            group.OutputChests.Add(node.Chest);
                        }
                        break;

                    case TileNodeKind.OutputOnlyChest:
                        group.ChestTiles.Add(current);
                        if (node.Chest != null && seenChests.Add(node.Chest))
                        {
                            group.OutputChests.Add(node.Chest);
                        }
                        break;

                    case TileNodeKind.Machine:
                        group.MachineTiles.Add(current);
                        if (node.Machine != null)
                        {
                            group.Machines.Add((current, node.Machine));
                        }
                        break;

                    case TileNodeKind.Connector:
                        group.ConnectorTiles.Add(current);
                        break;
                }

                for (int d = 0; d < EightDirections.Length; d++)
                {
                    Point neighbor = new(current.X + EightDirections[d].X, current.Y + EightDirections[d].Y);
                    if (!visited.Contains(neighbor) && nodes.ContainsKey(neighbor))
                    {
                        visited.Add(neighbor);
                        queue.Enqueue(neighbor);
                    }
                }
            }

            groups.Add(group);
        }

        return groups;
    }

    public static bool IsAutomatableMachine(SObject obj)
    {
        if (obj is Chest || obj is IndoorPot)
            return false;

        if (obj is CrabPot || obj is WoodChipper || obj is Cask)
            return true;

        if (obj.IsTapper())
            return true;

        if (obj.QualifiedItemId == AutoGrabberQid && obj.heldObject.Value is Chest)
            return true;

        var machineData = obj.GetMachineData();
        if (machineData == null)
            return false;

        // Do not automate animal/egg incubators so players retain control of hatching.
        if (machineData.IsIncubator)
            return false;

        return machineData.HasInput || machineData.HasOutput || (machineData.OutputRules != null && machineData.OutputRules.Count > 0);
    }
}
