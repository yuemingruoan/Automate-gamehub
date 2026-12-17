using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.Inventories;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace GameHub.Stardew.Automate;

/// <summary>
/// Executes Stardew Valley 1.6 output-pull and input-push automation for a connected <see cref="MachineGroup"/>.
/// Supports all native Data/Machines processors (Furnace, Heavy Furnace, Keg, Preserves Jar, Cheese Press,
/// Mayonnaise Machine, Loom, Oil Maker, Seed Maker, Recycling Machine, Charcoal Kiln, Crystalarium,
/// Dehydrator, Fish Smoker, Bait Maker, Cask, Bee House, Mushroom Log, Worm Bin, Solar Panel, etc.),
/// plus Crab Pot, Tapper / Heavy Tapper, Wood Chipper, and Auto-Grabber.
/// </summary>
internal static class MachineAutomation
{
    private const string AutoGrabberQid = "(BC)165";

    public static int ProcessGroup(MachineGroup group, Farmer player, AutomateConfig config)
    {
        if (!group.IsAutomated)
            return 0;

        int actions = 0;
        long playerId = player.UniqueMultiplayerID;

        // Build unified GroupInventory across all input chests in this group.
        GroupInventory? groupInventory = null;
        if (group.InputChests.Count > 0)
        {
            var invs = new List<IInventory>(group.InputChests.Count);
            for (int i = 0; i < group.InputChests.Count; i++)
            {
                IInventory chestInv = group.InputChests[i].GetItemsForPlayer(playerId);
                if (chestInv != null)
                    invs.Add(chestInv);
            }
            if (invs.Count > 0)
                groupInventory = new GroupInventory(invs);
        }

        for (int i = 0; i < group.Machines.Count; i++)
        {
            var (tile, machine) = group.Machines[i];

            // Pass 1: Pull finished outputs into connected output chests.
            if (TryPullOutput(group, tile, machine, player, playerId, config))
                actions++;

            // Pass 2: Push valid inputs from connected input chests into idle machines.
            if (groupInventory != null && TryPushInput(machine, groupInventory, player))
                actions++;
        }

        return actions;
    }

    private static bool TryPullOutput(
        MachineGroup group,
        Point tile,
        SObject machine,
        Farmer player,
        long playerId,
        AutomateConfig config)
    {
        // Auto-Grabber stores harvested animal items inside an internal Chest held in heldObject.
        if (machine.QualifiedItemId == AutoGrabberQid && machine.heldObject.Value is Chest grabberChest)
        {
            return DrainAutoGrabber(group.OutputChests, grabberChest, playerId);
        }

        if (!machine.readyForHarvest.Value || machine.heldObject.Value == null)
            return false;

        // Casks: honor location validity and optional Iridium-only harvesting.
        if (machine is Cask cask)
        {
            if (!cask.IsValidCaskLocation())
                return false;

            if (config.OnlyHarvestIridiumCasks && cask.heldObject.Value.Quality < SObject.bestQuality)
                return false;
        }

        MachineData? machineData = machine.GetMachineData();

        // Recalculate output on collect if required by Stardew 1.6 rule (e.g. Bee House flower honey).
        if (machineData?.OutputRules != null && !string.IsNullOrEmpty(machine.lastOutputRuleId.Value))
        {
            for (int r = 0; r < machineData.OutputRules.Count; r++)
            {
                MachineOutputRule rule = machineData.OutputRules[r];
                if (rule.Id == machine.lastOutputRuleId.Value && rule.RecalculateOnCollect)
                {
                    machine.OutputMachine(
                        machineData,
                        rule,
                        machine.lastInputItem.Value,
                        player,
                        group.Location,
                        probe: false,
                        heldObjectOnly: true);
                    break;
                }
            }
        }

        SObject? output = machine.heldObject.Value;
        if (output == null || output.Stack <= 0)
            return false;

        // Verify connected chests can hold the entire output stack before mutating machine state.
        if (!CanStoreCompletely(group.OutputChests, output, playerId))
            return false;

        Item triggerInput = machine.lastInputItem.Value ?? output.getOne();
        SObject previousOutputCopy = (SObject)output.getOne();

        // Transfer output into connected chests first; abort safely if anything unexpected remained.
        Item? remainder = StoreInChests(group.OutputChests, output, playerId);
        if (remainder != null && remainder.Stack > 0)
        {
            machine.heldObject.Value = remainder as SObject ?? output;
            return false;
        }

        // Reset machine state cleanly according to machine type.
        if (machine is CrabPot crabPot)
        {
            crabPot.heldObject.Value = null;
            crabPot.readyForHarvest.Value = false;
            crabPot.bait.Value = null;
            crabPot.tileIndexToShow = 710;
            crabPot.lidFlapping = true;
            crabPot.lidFlapTimer = 60f;
            player.gainExperience(Farmer.fishingSkill, 5);
            return true;
        }

        if (machine is WoodChipper chipper)
        {
            chipper.heldObject.Value = null;
            chipper.readyForHarvest.Value = false;
            chipper.MinutesUntilReady = 0;
            chipper.depositedItem.Value = null;
            chipper.showNextIndex.Value = false;
            return true;
        }

        if (machine is Cask harvestedCask)
        {
            harvestedCask.heldObject.Value = null;
            harvestedCask.readyForHarvest.Value = false;
            harvestedCask.MinutesUntilReady = 0;
            harvestedCask.agingRate.Value = 0f;
            harvestedCask.daysToMature.Value = 0f;
            harvestedCask.showNextIndex.Value = false;
            return true;
        }

        machine.heldObject.Value = null;
        machine.readyForHarvest.Value = false;
        machine.MinutesUntilReady = 0;
        machine.showNextIndex.Value = false;
        machine.ResetParentSheetIndex();

        // Tapper / Heavy Tapper: restart tree tapper product schedule directly via Tree.UpdateTapperProduct.
        if (machine.IsTapper())
        {
            Vector2 tileVec = new(tile.X, tile.Y);
            if (group.Location.terrainFeatures.TryGetValue(tileVec, out TerrainFeature? tf) && tf is Tree tree)
            {
                tree.UpdateTapperProduct(machine, previousOutputCopy, onlyPerformRemovals: false);
            }
            return true;
        }

        // Stardew 1.6 repeating machines (Crystalarium, Bee House, Worm Bin, Mushroom Log, Solar Panel, etc.):
        // invoke OutputCollected trigger if present so the machine immediately begins its next cycle.
        if (machineData != null && MachineDataUtility.TryGetMachineOutputRule(
                machine,
                machineData,
                MachineOutputTrigger.OutputCollected,
                triggerInput,
                player,
                group.Location,
                out MachineOutputRule? collectedRule,
                out _,
                out _,
                out _))
        {
            machine.OutputMachine(machineData, collectedRule, triggerInput, player, group.Location, probe: false);
        }
        else
        {
            machine.lastInputItem.Value = null;
            machine.lastOutputRuleId.Value = null;
        }

        return true;
    }

    private static bool TryPushInput(SObject machine, GroupInventory groupInventory, Farmer player)
    {
        // Auto-Grabbers and Tappers do not accept inputs.
        if (machine.QualifiedItemId == AutoGrabberQid || machine.IsTapper())
            return false;

        // Crab Pot bait loading (respects Luremaster profession via NeedsBait).
        if (machine is CrabPot crabPot)
        {
            if (crabPot.heldObject.Value != null || !crabPot.NeedsBait(player))
                return false;

            if (!HasAnyBait(groupInventory))
                return false;

            bool loaded = crabPot.AttemptAutoLoad(groupInventory, player);
            if (loaded)
                groupInventory.RemoveEmptySlots();
            return loaded;
        }

        // Already processing or waiting to be harvested.
        if (machine.heldObject.Value != null || machine.readyForHarvest.Value)
            return false;

        // Casks only load in valid cellar/aging locations.
        if (machine is Cask cask && !cask.IsValidCaskLocation())
            return false;

        // Wood Chipper uses its custom performObjectDropInAction override via AttemptAutoLoad.
        if (machine is WoodChipper)
        {
            bool chipped = machine.AttemptAutoLoad(groupInventory, player);
            if (chipped)
                groupInventory.RemoveEmptySlots();
            return chipped;
        }

        MachineData? machineData = machine.GetMachineData();
        if (machineData == null || !AcceptsItemInput(machineData))
            return false;

        if (!groupInventory.HasAny())
            return false;

        List<Item> candidates = groupInventory.SnapshotNonNullItems();
        IInventory? previousAutoLoad = SObject.autoLoadFrom;

        try
        {
            SObject.autoLoadFrom = groupInventory;

            for (int i = 0; i < candidates.Count; i++)
            {
                Item candidate = candidates[i];
                if (candidate == null || candidate.Stack <= 0)
                    continue;

                // Silent probe prevents HUD "Requires 5 Ore / 1 Coal" popup spam & sound spam on mismatched items.
                if (!machine.PlaceInMachine(machineData, candidate, probe: true, who: player, showMessages: false, playSounds: false))
                    continue;

                // Feed via Stardew 1.6's native performObjectDropInAction with autoLoadFrom bound to GroupInventory.
                // This consumes primary input and any AdditionalConsumedItems (e.g. Coal) cleanly from connected chests.
                if (machine.performObjectDropInAction(candidate, probe: false, who: player))
                {
                    groupInventory.RemoveEmptySlots();
                    return true;
                }
            }
        }
        finally
        {
            SObject.autoLoadFrom = previousAutoLoad;
        }

        return false;
    }

    private static bool AcceptsItemInput(MachineData machineData)
    {
        if (machineData.HasInput)
            return true;

        if (machineData.OutputRules == null || machineData.OutputRules.Count == 0)
            return false;

        for (int i = 0; i < machineData.OutputRules.Count; i++)
        {
            var triggers = machineData.OutputRules[i]?.Triggers;
            if (triggers == null)
                continue;

            for (int t = 0; t < triggers.Count; t++)
            {
                var trigger = triggers[t];
                if (trigger != null && trigger.Trigger.HasFlag(MachineOutputTrigger.ItemPlacedInMachine))
                    return true;
            }
        }

        return false;
    }

    private static bool DrainAutoGrabber(List<Chest> outputChests, Chest grabberChest, long playerId)
    {
        IInventory grabberItems = grabberChest.GetItemsForPlayer(playerId);
        if (grabberItems == null || !grabberItems.HasAny())
            return false;

        bool movedAny = false;
        for (int slot = grabberItems.Count - 1; slot >= 0; slot--)
        {
            Item? item = grabberItems[slot];
            if (item == null || item.Stack <= 0)
                continue;

            if (!CanStoreCompletely(outputChests, item, playerId))
                continue;

            Item? remainder = StoreInChests(outputChests, item, playerId);
            if (remainder == null || remainder.Stack <= 0)
            {
                grabberItems[slot] = null;
                movedAny = true;
            }
            else
            {
                grabberItems[slot] = remainder;
            }
        }

        if (movedAny)
            grabberItems.RemoveEmptySlots();

        return movedAny;
    }

    private static bool HasAnyBait(GroupInventory inventory)
    {
        List<Item> items = inventory.SnapshotNonNullItems();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Category == SObject.baitCategory)
                return true;
        }
        return false;
    }

    private static bool CanStoreCompletely(List<Chest> chests, Item item, long playerId)
    {
        int remaining = item.Stack;
        int maxStack = Math.Max(1, item.maximumStackSize());

        for (int i = 0; i < chests.Count && remaining > 0; i++)
        {
            Chest chest = chests[i];
            IInventory inv = chest.GetItemsForPlayer(playerId);
            if (inv == null)
                continue;

            int capacity = chest.GetActualCapacity();
            int nonNullSlots = 0;

            for (int slot = 0; slot < inv.Count && remaining > 0; slot++)
            {
                Item? existing = inv[slot];
                if (existing == null)
                    continue;

                nonNullSlots++;
                if (existing.canStackWith(item))
                {
                    remaining -= existing.getRemainingStackSpace();
                }
            }

            if (remaining > 0)
            {
                int freeSlots = Math.Max(0, capacity - nonNullSlots);
                remaining -= freeSlots * maxStack;
            }
        }

        return remaining <= 0;
    }

    private static Item? StoreInChests(List<Chest> chests, Item item, long playerId)
    {
        Item? current = item;

        // First pass: prefer chests that already contain a stackable item of the same kind.
        for (int i = 0; i < chests.Count && current != null && current.Stack > 0; i++)
        {
            Chest chest = chests[i];
            IInventory inv = chest.GetItemsForPlayer(playerId);
            if (inv == null)
                continue;

            bool hasMatchingStack = false;
            for (int slot = 0; slot < inv.Count; slot++)
            {
                if (inv[slot] is { } existing && existing.canStackWith(current))
                {
                    hasMatchingStack = true;
                    break;
                }
            }

            if (hasMatchingStack)
                current = chest.addItem(current);
        }

        // Second pass: place any remainder in the first chest with open slots.
        for (int i = 0; i < chests.Count && current != null && current.Stack > 0; i++)
        {
            current = chests[i].addItem(current);
        }

        return current;
    }
}
