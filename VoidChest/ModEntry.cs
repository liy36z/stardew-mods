using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.BigCraftables;
using StardewValley.Objects;

namespace VoidChest;

public class ModEntry : Mod
{
    internal static ModConfig Config { get; private set; }

    /// <summary>新物品未限定 ID（Data/BigCraftables 与制作配方的键）。</summary>
    internal const string VoidChestItemId = "VoidChest";

    /// <summary>新物品的限定 ID（(BC) 表示大件可放置物品）。</summary>
    internal const string VoidChestQualifiedId = "(BC)VoidChest";

    /// <summary>放在虚空箱上的标记，用于识别（与物品 ID 一起判断）。</summary>
    internal const string ModDataKey = "local.VoidChest";

    /// <summary>自定义贴图在游戏内容管线里的资产名。</summary>
    internal const string TextureAssetName = "Mods/local.VoidChest/assets/voidchest.png";

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();

        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(
            original: AccessTools.Method(typeof(Chest), nameof(Chest.addItem)),
            prefix: new HarmonyMethod(typeof(ModEntry).GetMethod(nameof(AddItemPrefix), BindingFlags.Static | BindingFlags.NonPublic))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(StardewValley.Object), nameof(StardewValley.Object.placementAction)),
            postfix: new HarmonyMethod(typeof(ModEntry).GetMethod(nameof(PlacementPostfix), BindingFlags.Static | BindingFlags.NonPublic))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Chest), nameof(Chest.GetActualCapacity)),
            postfix: new HarmonyMethod(typeof(ModEntry).GetMethod(nameof(CapacityPostfix), BindingFlags.Static | BindingFlags.NonPublic))
        );

        helper.Events.Content.AssetRequested += OnAssetRequested;
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
    }

    // ------------------------------------------------------------------
    // 物品与配方注册
    // ------------------------------------------------------------------

    private void OnAssetRequested(object sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(TextureAssetName))
        {
            // 显式从模组文件夹加载自定义贴图，避免游戏按默认内容管线找不到 "Mods/..." 资产
            e.LoadFromModFile<Texture2D>("assets/voidchest.png", AssetLoadPriority.Exclusive);
            return;
        }

        if (e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
        {
            e.Edit(asset =>
            {
                IDictionary<string, BigCraftableData> data = asset.AsDictionary<string, BigCraftableData>().Data;
                data[VoidChestItemId] = new BigCraftableData
                {
                    Name = "虚空箱",
                    DisplayName = "虚空箱",
                    Description = "只有一个格子，放进去的任何物品都会被立刻清除（包括无法出售的物品）。它是独立物品，不会与 Automate 等自动化模组连接。",
                    Price = 0,
                    Fragility = 0,
                    CanBePlacedOutdoors = true,
                    CanBePlacedIndoors = true,
                    IsLamp = false,
                    // 自定义贴图：16x32 一帧、共 6 帧（帧 0 关闭/图标，帧 1 关闭，帧 2~5 开盖动画）
                    Texture = TextureAssetName,
                    SpriteIndex = 0,
                    // 注意：不要添加 automate_storage 等标签，否则会被自动化模组当成可连接容器
                };
            });
        }
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))
        {
            e.Edit(asset =>
            {
                IDictionary<string, string> data = asset.AsDictionary<string, string>().Data;
                // 配方：30 木材 + 1 铁锭，默认解锁
                data["VoidChest"] = "388 30 335 1/Home/VoidChest/true/default/虚空箱";
            });
        }
    }

    // ------------------------------------------------------------------
    // 放置：把普通大件物体替换成可打开的 Chest
    // ------------------------------------------------------------------

    private static void PlacementPostfix(StardewValley.Object __instance, GameLocation location, int x, int y, bool __result)
    {
        if (!Config.Enabled || !__result || __instance == null || location == null)
            return;

        if (__instance.QualifiedItemId != VoidChestQualifiedId)
            return;

        Vector2 tile = new Vector2(x / 64, y / 64);
        if (!location.objects.TryGetValue(tile, out StardewValley.Object placed))
            return;

        if (placed is Chest || placed.QualifiedItemId != VoidChestQualifiedId)
            return;

        location.objects.Remove(tile);
        Chest chest = new Chest(true, tile, VoidChestItemId)
        {
            shakeTimer = 50
        };
        chest.modData[ModDataKey] = "1";
        location.objects.Add(tile, chest);
    }

    // ------------------------------------------------------------------
    // 清除物品
    // ------------------------------------------------------------------

    /// <summary>拦截往虚空箱里添加物品：直接返回 null，原版会把玩家放进去的那份物品移除掉。</summary>
    private static bool AddItemPrefix(Chest __instance, ref Item __result)
    {
        if (!Config.Enabled || !IsVoidChest(__instance))
            return true;

        __result = null;
        return false;
    }

    private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
    {
        if (!Config.Enabled || !Context.IsWorldReady)
            return;

        // 兜底：其它模组或存档读入等方式直接写进箱子列表的物品，也立刻清空
        foreach (GameLocation location in GetWorldLocations())
        {
            foreach (KeyValuePair<Vector2, StardewValley.Object> pair in location.objects.Pairs)
            {
                if (pair.Value is Chest chest && IsVoidChest(chest) && chest.Items.Count > 0)
                    chest.Items.Clear();
            }
        }
    }

    /// <summary>虚空箱只有 1 个格子（影响能否继续放入以及打开的界面格子数）。</summary>
    private static void CapacityPostfix(Chest __instance, ref int __result)
    {
        if (Config.Enabled && IsVoidChest(__instance))
            __result = 1;
    }

    internal static bool IsVoidChest(Chest chest)
    {
        if (chest == null)
            return false;

        return chest.QualifiedItemId == VoidChestQualifiedId || chest.modData.ContainsKey(ModDataKey);
    }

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

    // ------------------------------------------------------------------
    // GMCM
    // ------------------------------------------------------------------

    private void OnGameLaunched(object sender, GameLaunchedEventArgs e)
    {
        IGenericModConfigMenuApi configMenu = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (configMenu == null)
            return;

        configMenu.Register(
            ModManifest,
            reset: () => Config = new ModConfig(),
            save: () => Helper.WriteConfig(Config)
        );
        configMenu.AddSectionTitle(ModManifest, () => "虚空箱");
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.Enabled,
            setValue: value => Config.Enabled = value,
            name: () => "启用虚空箱清除",
            tooltip: () => "开启时放入虚空箱的物品会被立刻清除；关闭后虚空箱只当普通箱子用，不删除物品。"
        );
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
