using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Inventories;
using StardewValley.Network;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace JunimoChestAutoSorter;

/// <summary>祝尼魔箱自动整理的核心逻辑。</summary>
internal sealed class JunimoChestSorter
{
    /// <summary>与 Automate 一致的 8 方向邻接（含斜角）。</summary>
    private static readonly Vector2[] Neighbors =
    {
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1, 0), new(1, 0),
        new(-1, 1), new(0, 1), new(1, 1),
    };

    private readonly ModEntry mod;
    private int totalMoved;

    public JunimoChestSorter(ModEntry mod)
    {
        this.mod = mod;
    }

    private ModConfig Config => mod.Config;

    /// <summary>执行一次整理，返回本次移动的物品数量。</summary>
    public int RunOnce(bool force = false)
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer)
            return 0;

        if (Game1.activeClickableMenu != null || Game1.eventUp)
            return 0;

        if (!Config.Enabled && !force)
            return 0;

        FarmerTeam team = Game1.player?.team;
        if (team == null)
            return 0;

        Inventory junimoInventory = team.GetOrCreateGlobalInventory(FarmerTeam.GlobalInventoryId_JunimoChest);
        if (junimoInventory == null || !junimoInventory.HasAny())
            return 0;

        // 玩家正打开祝尼魔箱时（或多人模式下有人正在操作共享物品栏）不处理
        NetMutex junimoMutex = team.GetOrCreateGlobalInventoryMutex(FarmerTeam.GlobalInventoryId_JunimoChest);
        if (junimoMutex != null && junimoMutex.IsLocked())
            return 0;

        List<DestinationChest> destinations = FindDestinations(out _);
        if (destinations.Count == 0)
            return 0;

        int moved = MoveItems(junimoInventory, destinations);
        if (moved > 0)
        {
            junimoInventory.RemoveEmptySlots();
            totalMoved += moved;

            if (Config.LogMovedItems)
                mod.Monitor.Log($"从祝尼魔箱整理出 {moved} 个物品（可用目标箱 {destinations.Count} 个）。", LogLevel.Debug);
        }

        return moved;
    }

    /// <summary>打印当前状态，用于游戏内排查。</summary>
    public void LogStatus()
    {
        if (!Context.IsWorldReady || Game1.player?.team == null)
        {
            mod.Monitor.Log("请先载入存档。", LogLevel.Warn);
            return;
        }

        var report = new StringBuilder();
        report.AppendLine("祝尼魔箱自动整理状态：");
        report.AppendLine($"  启用={Config.Enabled}，地板/小径作为连接={Config.UseFloorAsConnector}，间隔={Config.CheckIntervalTicks} 刻，累计整理={totalMoved} 个物品");

        Inventory junimoInventory = Game1.player.team.GetOrCreateGlobalInventory(FarmerTeam.GlobalInventoryId_JunimoChest);
        int stacks = 0;
        int count = 0;
        if (junimoInventory != null)
        {
            foreach (Item item in junimoInventory)
            {
                if (item == null)
                    continue;
                stacks++;
                count += item.Stack;
            }
        }
        report.AppendLine($"  祝尼魔共享物品栏：{stacks} 组 / {count} 个物品");

        List<DestinationChest> destinations = FindDestinations(out List<GameLocation> junimoLocations);
        report.AppendLine($"  含祝尼魔箱的地点（{junimoLocations.Count}）：{(junimoLocations.Count == 0 ? "无" : string.Join("、", junimoLocations.ConvertAll(p => p.NameOrUniqueName)))}");
        report.AppendLine($"  相连且可作为目标的箱子（{destinations.Count}）：");
        foreach (DestinationChest destination in destinations)
        {
            report.AppendLine($"    - {destination.LocationName} ({destination.Tile.X},{destination.Tile.Y}) {destination.Chest.DisplayName}，容量 {destination.Chest.GetActualCapacity()}，已有 {destination.Chest.Items.Count} 组");
        }

        mod.Monitor.Log(report.ToString(), LogLevel.Info);
    }

    // ------------------------------------------------------------------
    // 查找祝尼魔箱与连接的目标箱子
    // ------------------------------------------------------------------

    private List<DestinationChest> FindDestinations(out List<GameLocation> junimoLocations)
    {
        junimoLocations = new List<GameLocation>();
        var found = new List<DestinationChest>();
        var seenChests = new HashSet<Chest>(ReferenceComparer<Chest>.Instance);

        foreach (GameLocation location in GetWorldLocations())
        {
            List<Vector2> junimoTiles = null;
            foreach (KeyValuePair<Vector2, StardewValley.Object> pair in location.objects.Pairs)
            {
                if (pair.Value is Chest chest && chest.SpecialChestType == Chest.SpecialChestTypes.JunimoChest)
                {
                    junimoTiles ??= new List<Vector2>();
                    junimoTiles.Add(pair.Key);
                }
            }

            if (junimoTiles == null)
                continue;

            junimoLocations.Add(location);

            // 从每个祝尼魔箱出发做洪泛：可穿过祝尼魔箱、目标箱子，以及（配置开启时）地板/小径
            var visited = new HashSet<Vector2>();
            var queue = new Queue<Vector2>();
            foreach (Vector2 tile in junimoTiles)
            {
                if (visited.Add(tile))
                    queue.Enqueue(tile);
            }

            while (queue.Count > 0)
            {
                Vector2 current = queue.Dequeue();
                foreach (Vector2 offset in Neighbors)
                {
                    Vector2 next = current + offset;
                    if (!visited.Add(next))
                        continue;

                    if (location.objects.TryGetValue(next, out StardewValley.Object obj) && obj is Chest chest)
                    {
                        if (IsDestinationChest(chest))
                        {
                            if (seenChests.Add(chest))
                            {
                                found.Add(new DestinationChest
                                {
                                    Chest = chest,
                                    Tile = next,
                                    LocationName = location.NameOrUniqueName ?? location.Name ?? string.Empty,
                                });
                            }

                            // 允许通过箱子继续延伸连接（箱子链）
                            queue.Enqueue(next);
                        }
                        else if (chest.SpecialChestType == Chest.SpecialChestTypes.JunimoChest)
                        {
                            queue.Enqueue(next);
                        }
                    }
                    else if (Config.UseFloorAsConnector
                        && location.terrainFeatures.TryGetValue(next, out TerrainFeature feature)
                        && feature is Flooring)
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }

        found.Sort((a, b) =>
        {
            int compare = string.Compare(a.LocationName, b.LocationName, StringComparison.Ordinal);
            if (compare != 0)
                return compare;
            compare = a.Tile.Y.CompareTo(b.Tile.Y);
            return compare != 0 ? compare : a.Tile.X.CompareTo(b.Tile.X);
        });

        return found;
    }

    /// <summary>获取世界上的所有地点，包括农场建筑（鸡舍、小屋、畜棚等）的室内。</summary>
    private static List<GameLocation> GetWorldLocations()
    {
        var result = new List<GameLocation>();
        var seen = new HashSet<GameLocation>(ReferenceComparer<GameLocation>.Instance);

        foreach (GameLocation location in Game1.locations)
            AddLocation(location, result, seen, 0);

        return result;
    }

    private static void AddLocation(GameLocation location, List<GameLocation> result, HashSet<GameLocation> seen, int depth)
    {
        if (location == null || depth > 3 || !seen.Add(location))
            return;

        result.Add(location);

        foreach (Building building in location.buildings)
            AddLocation(building?.GetIndoors(), result, seen, depth + 1);
    }

    /// <summary>判断一个箱子能否作为整理目标：玩家放置的普通箱子或大箱子。</summary>
    private static bool IsDestinationChest(Chest chest)
    {
        if (chest == null)
            return false;

        if (!chest.playerChest.Value)
            return false;

        if (chest.fridge.Value || chest.giftbox.Value)
            return false;

        if (chest.GlobalInventoryId != null)
            return false;

        // 虚空箱（VoidChest 模组）会删除放进其中的物品，不能作为整理目标或连接通道
        if (chest.QualifiedItemId == "(BC)VoidChest" || chest.modData.ContainsKey("local.VoidChest"))
            return false;

        return chest.SpecialChestType == Chest.SpecialChestTypes.None
            || chest.SpecialChestType == Chest.SpecialChestTypes.BigChest;
    }

    // ------------------------------------------------------------------
    // 物品移动
    // ------------------------------------------------------------------

    private int MoveItems(Inventory junimoInventory, List<DestinationChest> destinations)
    {
        int movedTotal = 0;

        for (int slot = junimoInventory.Count - 1; slot >= 0; slot--)
        {
            Item source = junimoInventory[slot];
            if (!IsSortable(source))
                continue;

            foreach (DestinationChest destination in destinations)
            {
                if (source == null)
                    break;

                Chest chest = destination.Chest;

                // 箱子正在被玩家打开/使用时跳过
                NetMutex mutex = chest.GetMutex();
                if (mutex != null && mutex.IsLocked())
                    continue;

                IInventory target = chest.GetItemsForPlayer();
                if (target == null)
                    continue;

                // 核心规则：目标箱子里必须已经有该物品
                if (!ContainsItem(target, source))
                    continue;

                // 1) 合并到可堆叠的已有堆叠（同物品、同品质等）
                for (int i = 0; i < target.Count && source != null && source.Stack > 0; i++)
                {
                    Item existing = target[i];
                    if (existing == null || !existing.canStackWith(source))
                        continue;

                    int max = existing.maximumStackSize();
                    if (existing.Stack >= max)
                        continue;

                    int before = source.Stack;
                    int overflow = existing.addToStack(source);
                    int moved = before - overflow;
                    if (moved <= 0)
                        continue;

                    source = source.ConsumeStack(moved);
                    junimoInventory[slot] = source;
                    movedTotal += moved;

                    if (Config.LogMovedItems)
                        mod.Monitor.Log($"移动 {moved} 个 {existing.DisplayName} → {destination.LocationName} ({destination.Tile.X},{destination.Tile.Y}) {chest.DisplayName}", LogLevel.Debug);
                }

                // 2) 箱子里已有该物品（按物品 ID 判断），剩余部分（例如不同品质）放入该箱子的空位
                if (source != null && source.Stack > 0)
                {
                    int capacity = chest.GetActualCapacity();
                    int emptyIndex = -1;
                    for (int i = 0; i < target.Count && i < capacity; i++)
                    {
                        if (target[i] == null)
                        {
                            emptyIndex = i;
                            break;
                        }
                    }

                    if (emptyIndex >= 0)
                    {
                        int moved = source.Stack;
                        Item itemToMove = source;
                        junimoInventory[slot] = null; // 先从祝尼魔箱摘除，再放入目标箱子
                        target[emptyIndex] = itemToMove;
                        source = null;
                        movedTotal += moved;

                        if (Config.LogMovedItems)
                            mod.Monitor.Log($"移动 {moved} 个 {itemToMove.DisplayName} → {destination.LocationName} ({destination.Tile.X},{destination.Tile.Y}) {chest.DisplayName}", LogLevel.Debug);
                    }
                    else if (target.Count < capacity)
                    {
                        int moved = source.Stack;
                        Item itemToMove = source;
                        junimoInventory[slot] = null;
                        target.Add(itemToMove);
                        source = null;
                        movedTotal += moved;

                        if (Config.LogMovedItems)
                            mod.Monitor.Log($"移动 {moved} 个 {itemToMove.DisplayName} → {destination.LocationName} ({destination.Tile.X},{destination.Tile.Y}) {chest.DisplayName}", LogLevel.Debug);
                    }
                }
            }
        }

        return movedTotal;
    }

    private static bool IsSortable(Item item)
    {
        return item != null && item.Stack > 0 && item.maximumStackSize() > 1;
    }

    /// <summary>目标箱子中是否已有该物品（按 QualifiedItemId 匹配，不限品质；合并时仍按原版堆叠规则）。</summary>
    private static bool ContainsItem(IInventory inventory, Item item)
    {
        string id = item.QualifiedItemId;
        for (int i = 0; i < inventory.Count; i++)
        {
            Item existing = inventory[i];
            if (existing != null && existing.QualifiedItemId == id)
                return true;
        }

        return false;
    }

    private sealed class DestinationChest
    {
        public Chest Chest;
        public Vector2 Tile;
        public string LocationName;
    }

    private sealed class ReferenceComparer<T> : IEqualityComparer<T>
        where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new ReferenceComparer<T>();

        public bool Equals(T x, T y)
        {
            return ReferenceEquals(x, y);
        }

        public int GetHashCode(T obj)
        {
            return RuntimeHelpers.GetHashCode(obj);
        }
    }
}
