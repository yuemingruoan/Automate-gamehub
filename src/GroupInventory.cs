using System;
using System.Collections;
using System.Collections.Generic;
using StardewValley;
using StardewValley.Inventories;

namespace GameHub.Stardew.Automate;

/// <summary>
/// Unified <see cref="IInventory"/> facade over all input chests in a connected machine group.
/// Enables Stardew Valley 1.6's native <see cref="StardewValley.Object.autoLoadFrom"/> mechanism
/// to pull primary inputs and secondary ingredients (e.g. Coal for Furnace/Fish Smoker) across multiple chests.
/// </summary>
internal sealed class GroupInventory : IInventory
{
    private readonly List<IInventory> _inventories;

    public GroupInventory(List<IInventory> inventories)
    {
        _inventories = inventories;
    }

    public bool IsLocalPlayerInventory
    {
        get => false;
        set { }
    }

    public long LastTickSlotChanged
    {
        get
        {
            long max = 0;
            for (int i = 0; i < _inventories.Count; i++)
            {
                long t = _inventories[i].LastTickSlotChanged;
                if (t > max) max = t;
            }
            return max;
        }
    }

    public int Count
    {
        get
        {
            int total = 0;
            for (int i = 0; i < _inventories.Count; i++)
                total += _inventories[i].Count;
            return total;
        }
    }

    public bool IsReadOnly => false;

    public Item this[int index]
    {
        get
        {
            var (inv, localIndex) = ResolveIndex(index);
            return inv[localIndex];
        }
        set
        {
            var (inv, localIndex) = ResolveIndex(index);
            inv[localIndex] = value;
        }
    }

    public bool HasAny()
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].HasAny())
                return true;
        }
        return false;
    }

    public bool HasEmptySlots()
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].HasEmptySlots())
                return true;
        }
        return false;
    }

    public int CountItemStacks()
    {
        int total = 0;
        for (int i = 0; i < _inventories.Count; i++)
            total += _inventories[i].CountItemStacks();
        return total;
    }

    public bool ContainsId(string itemId)
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].ContainsId(itemId))
                return true;
        }
        return false;
    }

    public bool ContainsId(string itemId, int minimum)
    {
        return CountId(itemId) >= minimum;
    }

    public int CountId(string itemId)
    {
        int total = 0;
        for (int i = 0; i < _inventories.Count; i++)
            total += _inventories[i].CountId(itemId);
        return total;
    }

    public IEnumerable<Item> GetById(string itemId)
    {
        var results = new List<Item>();
        for (int i = 0; i < _inventories.Count; i++)
            results.AddRange(_inventories[i].GetById(itemId));
        return results;
    }

    public int Reduce(Item item, int count, bool reduceRemainderFromInventory = false)
    {
        if (item == null || count <= 0)
            return 0;

        int reduced = 0;
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].Contains(item))
            {
                reduced = _inventories[i].Reduce(item, count, reduceRemainderFromInventory: false);
                break;
            }
        }

        if (reduceRemainderFromInventory && reduced < count)
        {
            reduced += ReduceId(item.QualifiedItemId, count - reduced);
        }

        return reduced;
    }

    public int ReduceId(string itemId, int count)
    {
        if (string.IsNullOrEmpty(itemId) || count <= 0)
            return 0;

        int remaining = count;
        for (int i = 0; i < _inventories.Count && remaining > 0; i++)
        {
            int taken = _inventories[i].ReduceId(itemId, remaining);
            remaining -= taken;
        }
        return count - remaining;
    }

    public bool RemoveButKeepEmptySlot(Item item)
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].RemoveButKeepEmptySlot(item))
                return true;
        }
        return false;
    }

    public void RemoveEmptySlots()
    {
        for (int i = 0; i < _inventories.Count; i++)
            _inventories[i].RemoveEmptySlots();
    }

    public List<Item> SnapshotNonNullItems()
    {
        var snapshot = new List<Item>();
        for (int i = 0; i < _inventories.Count; i++)
        {
            IInventory inv = _inventories[i];
            for (int slot = 0; slot < inv.Count; slot++)
            {
                Item? item = inv[slot];
                if (item != null && item.Stack > 0)
                    snapshot.Add(item);
            }
        }
        return snapshot;
    }

    public IEnumerator<Item> GetEnumerator()
    {
        // Snapshot so machine input consumption modifying underlying chest slots never invalidates enumeration.
        return SnapshotNonNullItems().GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Add(Item item)
    {
        if (_inventories.Count > 0)
            _inventories[0].Add(item);
    }

    public void AddRange(ICollection<Item> collection)
    {
        if (_inventories.Count > 0)
            _inventories[0].AddRange(collection);
    }

    public void Clear()
    {
        for (int i = 0; i < _inventories.Count; i++)
            _inventories[i].Clear();
    }

    public bool Contains(Item item)
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].Contains(item))
                return true;
        }
        return false;
    }

    public void CopyTo(Item[] array, int arrayIndex)
    {
        int offset = arrayIndex;
        for (int i = 0; i < _inventories.Count; i++)
        {
            _inventories[i].CopyTo(array, offset);
            offset += _inventories[i].Count;
        }
    }

    public IList<Item> GetRange(int index, int count)
    {
        var list = new List<Item>(count);
        for (int i = 0; i < count; i++)
            list.Add(this[index + i]);
        return list;
    }

    public int IndexOf(Item item)
    {
        int offset = 0;
        for (int i = 0; i < _inventories.Count; i++)
        {
            int local = _inventories[i].IndexOf(item);
            if (local >= 0)
                return offset + local;
            offset += _inventories[i].Count;
        }
        return -1;
    }

    public void Insert(int index, Item item)
    {
        var (inv, localIndex) = ResolveIndex(index);
        inv.Insert(localIndex, item);
    }

    public void OverwriteWith(IList<Item> list)
    {
        throw new NotSupportedException("GroupInventory does not support OverwriteWith across multiple chests.");
    }

    public bool Remove(Item item)
    {
        for (int i = 0; i < _inventories.Count; i++)
        {
            if (_inventories[i].Remove(item))
                return true;
        }
        return false;
    }

    public void RemoveAt(int index)
    {
        var (inv, localIndex) = ResolveIndex(index);
        inv.RemoveAt(localIndex);
    }

    public void RemoveRange(int index, int count)
    {
        for (int i = count - 1; i >= 0; i--)
            RemoveAt(index + i);
    }

    private (IInventory Inventory, int LocalIndex) ResolveIndex(int index)
    {
        int remaining = index;
        for (int i = 0; i < _inventories.Count; i++)
        {
            int c = _inventories[i].Count;
            if (remaining < c)
                return (_inventories[i], remaining);
            remaining -= c;
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }
}
