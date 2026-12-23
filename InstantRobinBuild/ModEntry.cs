using System;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Menus;

namespace InstantRobinBuild;

public class ModEntry : Mod
{
    internal static ModConfig Config { get; private set; }

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();

        // 让罗宾的建造界面把建造天数当作 0：界面文字、罗宾对话、建筑升级都会按“立即完成”处理
        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(
            original: AccessTools.PropertyGetter(typeof(CarpenterMenu.BlueprintEntry), nameof(CarpenterMenu.BlueprintEntry.BuildDays)),
            prefix: new HarmonyMethod(typeof(ModEntry).GetMethod(nameof(BlueprintBuildDaysPrefix), BindingFlags.Static | BindingFlags.NonPublic))
        );

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
    }

    /// <summary>把罗宾界面里读取到的建筑建造天数强制当作 0（实际放置后由本模组立刻调用游戏原版 FinishConstruction 完工）。</summary>
    private static bool BlueprintBuildDaysPrefix(ref int __result)
    {
        if (!Config.Enabled)
            return true;

        __result = 0;
        return false;
    }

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
        configMenu.AddSectionTitle(ModManifest, () => "罗宾建造立即完成");
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.Enabled,
            setValue: value => Config.Enabled = value,
            name: () => "启用立即建造 / 立即升级",
            tooltip: () => "在罗宾处选完位置确认后，建筑、建筑升级和房屋升级立刻完成，不用等到第二天。"
        );
    }

    private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
    {
        if (!Config.Enabled || !Context.IsWorldReady || !Context.IsMainPlayer)
            return;

        // 新放置的建筑、或罗宾处的建筑升级：还有建造/升级天数就直接调用原版完工逻辑
        foreach (GameLocation location in Game1.locations)
        {
            if (location == null)
                continue;

            foreach (Building building in location.buildings)
            {
                if (building == null)
                    continue;

                if (building.daysOfConstructionLeft.Value > 0 || building.daysUntilUpgrade.Value > 0)
                {
                    building.FinishConstruction();
                    Monitor.Log($"已立即完成建筑：{building.buildingType.Value}", LogLevel.Trace);
                }
            }
        }

        // 罗宾处的房屋升级：立即完成（与游戏每天睡觉时的处理一致）
        Farmer player = Game1.player;
        if (player != null && player.daysUntilHouseUpgrade.Value > 0)
        {
            CompleteHouseUpgrade(player);
            Monitor.Log($"已立即完成房屋升级：等级 {player.HouseUpgradeLevel}", LogLevel.Trace);
        }
    }

    private void CompleteHouseUpgrade(Farmer player)
    {
        FarmHouse home = Utility.getHomeOfFarmer(player);
        if (home == null)
            return;

        int nextLevel = player.HouseUpgradeLevel + 1;
        home.moveObjectsForHouseUpgrade(nextLevel);
        player.HouseUpgradeLevel = nextLevel;
        player.daysUntilHouseUpgrade.Value = -1;
        home.setMapForUpgradeLevel(nextLevel);
        Game1.stats.checkForBuildingUpgradeAchievements();
        player.autoGenerateActiveDialogueEvent("houseUpgrade_" + nextLevel);
    }
}
