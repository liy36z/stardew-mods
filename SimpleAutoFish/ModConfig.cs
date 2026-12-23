using StardewModdingAPI.Utilities;

namespace SimpleAutoFish;

/// <summary>模组配置，保存在 config.json 中。</summary>
public class ModConfig
{
    /// <summary>总开关。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>游戏内切换自动钓鱼开/关的按键（默认键盘 F8、手柄 Back/视图键）。</summary>
    public KeybindList ToggleKey { get; set; } = KeybindList.Parse("F8, ControllerBack");

    /// <summary>拿鱼竿面向可钓鱼的水面时自动抛竿（满蓄力）。</summary>
    public bool AutoCast { get; set; } = true;

    /// <summary>鱼咬钩时自动提竿进入钓鱼小游戏。</summary>
    public bool AutoHook { get; set; } = true;

    /// <summary>钓鱼小游戏中绿条自动跟随鱼并自动钓上（按不按键都行）。</summary>
    public bool AutoMinigame { get; set; } = true;

    /// <summary>钓上来后自动把鱼收进背包，不需要再按一次。</summary>
    public bool AutoCollect { get; set; } = true;
}
