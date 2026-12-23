using System;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace JunimoChestAutoSorter;

public class ModEntry : Mod
{
    internal ModConfig Config { get; private set; }

    private JunimoChestSorter sorter;

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();
        sorter = new JunimoChestSorter(this);

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;

        helper.ConsoleCommands.Add("jcs_sort", "立即执行一次祝尼魔箱自动整理。", (command, args) =>
        {
            int moved = sorter.RunOnce(force: true);
            Monitor.Log($"祝尼魔箱自动整理：本次移动了 {moved} 个物品。", LogLevel.Info);
        });
        helper.ConsoleCommands.Add("jcs_status", "显示祝尼魔箱自动整理的状态、祝尼魔箱和已连接的箱子。", (command, args) => sorter.LogStatus());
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
        configMenu.AddSectionTitle(ModManifest, () => "祝尼魔箱自动整理");
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.Enabled,
            setValue: value => Config.Enabled = value,
            name: () => "启用自动整理",
            tooltip: () => "关闭后模组不会移动任何物品。"
        );
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.UseFloorAsConnector,
            setValue: value => Config.UseFloorAsConnector = value,
            name: () => "地板/小径作为连接",
            tooltip: () => "开启时：铺设的地板或小径（Flooring）会把祝尼魔箱与路径尽头的箱子视为相连。关闭时：只认紧邻（含斜角）的祝尼魔箱和彼此相连的箱子链。"
        );
        configMenu.AddNumberOption(
            ModManifest,
            getValue: () => Config.CheckIntervalTicks,
            setValue: value => Config.CheckIntervalTicks = Math.Clamp(value, 1, 600),
            name: () => "检查间隔（游戏刻）",
            tooltip: () => "每隔多少游戏刻检查一次，60 刻约为 1 秒。",
            min: 5,
            max: 600,
            interval: 5
        );
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.LogMovedItems,
            setValue: value => Config.LogMovedItems = value,
            name: () => "记录移动日志",
            tooltip: () => "把每次移动的物品写入 SMAPI 控制台，便于排查问题。"
        );
    }

    private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
    {
        if (!Config.Enabled)
            return;

        int interval = Math.Max(1, Config.CheckIntervalTicks);
        if (!e.IsMultipleOf((uint)interval))
            return;

        sorter.RunOnce();
    }
}
