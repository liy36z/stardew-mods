using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Menus;
using StardewValley.Objects;

namespace ChestAutoSortOnClose;

public class ModEntry : Mod
{
    internal ModConfig Config { get; private set; }

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();

        helper.Events.Display.MenuChanged += OnMenuChanged;
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
    }

    private void OnMenuChanged(object sender, MenuChangedEventArgs e)
    {
        if (!Config.Enabled)
            return;

        if (e.OldMenu is not ItemGrabMenu oldMenu)
            return;

        if (oldMenu.context is not Chest chest)
            return;

        if (chest.fridge.Value && !Config.IncludeFridge)
            return;

        IInventory items = chest.GetItemsForPlayer();
        if (items == null || items.Count == 0)
            return;

        // 使用原版“整理”按钮的逻辑：合并同类堆叠并排序
        ItemGrabMenu.organizeItemsInList(items);

        if (Config.LogSortedChests)
            Monitor.Log($"已整理 {chest.DisplayName}（{items.Count} 组物品）。", LogLevel.Debug);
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
        configMenu.AddSectionTitle(ModManifest, () => "关闭箱子后自动整理");
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.Enabled,
            setValue: value => Config.Enabled = value,
            name: () => "启用关闭后自动整理",
            tooltip: () => "关闭后，关闭箱子界面时不会再自动排序。"
        );
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.IncludeFridge,
            setValue: value => Config.IncludeFridge = value,
            name: () => "也包括冰箱",
            tooltip: () => "开启时，关闭冰箱界面也会自动整理冰箱里的物品。"
        );
        configMenu.AddBoolOption(
            ModManifest,
            getValue: () => Config.LogSortedChests,
            setValue: value => Config.LogSortedChests = value,
            name: () => "记录整理日志",
            tooltip: () => "把每次整理的箱子写入 SMAPI 控制台，便于排查问题。"
        );
    }
}
