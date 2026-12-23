using System;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Tools;

namespace SimpleAutoFish;

public class ModEntry : Mod
{
    internal ModConfig Config { get; private set; }

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.Input.ButtonsChanged += OnButtonsChanged;
    }

    private void OnButtonsChanged(object sender, ButtonsChangedEventArgs e)
    {
        if (!Context.IsWorldReady)
            return;

        if (!Config.ToggleKey.JustPressed())
            return;

        Config.Enabled = !Config.Enabled;
        Helper.WriteConfig(Config);

        Game1.addHUDMessage(new HUDMessage(Config.Enabled
            ? "自动钓鱼：已开启"
            : "自动钓鱼：已暂停（再按一次恢复）"));
        Monitor.Log($"自动钓鱼已{(Config.Enabled ? "开启" : "暂停")}（切换键：{Config.ToggleKey}）。", LogLevel.Info);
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
        configMenu.AddSectionTitle(ModManifest, () => "简易自动钓鱼");
        configMenu.AddBoolOption(ModManifest, () => Config.Enabled, value => Config.Enabled = value,
            () => "启用", () => "总开关，关闭后不再自动钓鱼。");
        configMenu.AddKeybindList(ModManifest, () => Config.ToggleKey, value => Config.ToggleKey = value,
            () => "开关自动钓鱼按键", () => "游戏内按这个键可以随时暂停/恢复自动钓鱼，默认键盘 F8、手柄 Back（视图/选择）键。");
        configMenu.AddBoolOption(ModManifest, () => Config.AutoCast, value => Config.AutoCast = value,
            () => "自动抛竿", () => "拿着鱼竿面向可钓鱼的水面时自动满蓄力抛竿。");
        configMenu.AddBoolOption(ModManifest, () => Config.AutoHook, value => Config.AutoHook = value,
            () => "自动提竿", () => "鱼咬钩（出现感叹号）时自动提竿进入钓鱼小游戏。");
        configMenu.AddBoolOption(ModManifest, () => Config.AutoMinigame, value => Config.AutoMinigame = value,
            () => "绿条跟随自动钓上", () => "钓鱼小游戏中绿条自动跟着鱼走，不管按不按键都会自动把鱼钓上来。");
        configMenu.AddBoolOption(ModManifest, () => Config.AutoCollect, value => Config.AutoCollect = value,
            () => "自动收鱼", () => "钓上来后自动把鱼收进背包，不用再按一次。");
    }

    private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
    {
        if (!Config.Enabled || !Context.IsWorldReady)
            return;

        Farmer player = Game1.player;
        if (player == null)
            return;

        UpdateMinigame(player);

        if (Game1.activeClickableMenu != null && Game1.activeClickableMenu is not BobberBar)
            return;

        if (player.CurrentTool is not FishingRod rod)
            return;

        UpdateRod(player, rod);
    }

    // ------------------------------------------------------------------
    // 钓鱼小游戏：绿条自动跟随鱼
    // ------------------------------------------------------------------

    private void UpdateMinigame(Farmer player)
    {
        if (!Config.AutoMinigame)
            return;

        if (Game1.activeClickableMenu is not BobberBar bar)
            return;

        if (bar.fadeOut || bar.handledFishResult || bar.distanceFromCatching <= 0f || bar.bobberBarHeight <= 0)
            return;

        // 以当前鱼的位置为准，并朝鱼的目标位置做少量预判，让绿条跟随更顺滑
        float fishPosition = bar.bobberPosition;
        if (bar.bobberTargetPosition >= 0f)
        {
            float lead = Math.Clamp(bar.bobberTargetPosition - fishPosition, -bar.bobberBarHeight, bar.bobberBarHeight) / 4f;
            fishPosition += lead;
        }

        // 原版命中判定：绿条有效区域顶部 = bobberBarPos - 32，中心 = bobberBarPos - 32 + 高度/2；
        // 鱼的有效区域为 [bobberPosition - 16, bobberPosition + 12]，中心约为 bobberPosition - 2。
        float targetBarPos = fishPosition + 30f - bar.bobberBarHeight / 2f;
        targetBarPos = Math.Clamp(targetBarPos, 0f, 568 - bar.bobberBarHeight);

        // 每个游戏刻把绿条放回鱼的位置并清掉速度，这样不论玩家按不按键，绿条都稳定套住鱼
        bar.bobberBarPos = targetBarPos;
        bar.bobberBarSpeed = 0f;
    }

    // ------------------------------------------------------------------
    // 鱼竿：自动提竿 / 自动收鱼 / 自动抛竿
    // ------------------------------------------------------------------

    private void UpdateRod(Farmer player, FishingRod rod)
    {
        // 鱼咬钩（感叹号）时自动提竿
        if (Config.AutoHook
            && rod.isNibbling
            && !rod.isReeling
            && !rod.hit
            && !rod.pullingOutOfWater
            && !rod.fishCaught
            && !rod.showingTreasure)
        {
            rod.DoFunction(player.currentLocation, 1, 1, 1, player);
        }

        // 小游戏结束后自动把鱼收进背包（不需要按键）
        if (Config.AutoCollect && rod.fishCaught)
        {
            rod.doneHoldingFish(player);
        }

        // 蓄力以及蓄力后的抛竿动画期间都保持满蓄力
        // （beginUsing 会把 castingPower 清零，而松手判定会在下一帧立刻开始抛竿，所以必须在 isCasting 阶段也持续写回 1）
        if (rod.isTimingCast || rod.isCasting)
        {
            rod.castingPower = 1f;
        }

        // 自动抛竿：拿着鱼竿、空闲且满蓄力落点在水面时自动开始抛竿
        if (Config.AutoCast
            && Game1.activeClickableMenu == null
            && !Game1.eventUp
            && player.CanMove
            && !player.UsingTool
            && !rod.isCasting
            && !rod.isTimingCast
            && !rod.isFishing
            && !rod.isNibbling
            && !rod.isReeling
            && !rod.hit
            && !rod.pullingOutOfWater
            && !rod.fishCaught
            && !rod.showingTreasure
            && !rod.castedButBobberStillInAir
            && CanCastAtWater(player))
        {
            rod.castingPower = 1f;
            Game1.pressUseToolButton();
        }
    }

    /// <summary>
    /// 按原版满蓄力抛竿公式预测浮漂的落点格子，判断那里是否可以钓鱼，
    /// 避免面向没有水的地方时反复空挥鱼竿。
    /// </summary>
    private static bool CanCastAtWater(Farmer player)
    {
        GameLocation location = player.currentLocation;
        if (location == null || !location.canFishHere())
            return false;

        int level = player.FishingLevel;
        int addedDistance = level >= 15 ? 4 : level >= 8 ? 3 : level >= 4 ? 2 : level >= 1 ? 1 : 0;
        Point standing = player.StandingPixel;
        float x = standing.X;
        float y = standing.Y;

        switch (player.FacingDirection)
        {
            case 0:
                y -= (addedDistance + 3) * 64;
                break;
            case 1:
                x += (addedDistance + 4) * 64 - 8;
                break;
            case 2:
                y += (addedDistance + 3) * 64;
                break;
            case 3:
                x -= (addedDistance + 4) * 64 - 8;
                break;
            default:
                return false;
        }

        int tileX = (int)(x / 64f);
        int tileY = (int)(y / 64f);
        return location.isTileFishable(tileX, tileY);
    }
}
