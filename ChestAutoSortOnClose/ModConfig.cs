namespace ChestAutoSortOnClose;

/// <summary>模组配置，保存在 config.json 中。</summary>
public class ModConfig
{
    /// <summary>是否启用关闭箱子后自动整理。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>是否也整理冰箱（农舍厨房的冰箱）。</summary>
    public bool IncludeFridge { get; set; } = true;

    /// <summary>是否在 SMAPI 控制台记录整理了哪个箱子。</summary>
    public bool LogSortedChests { get; set; } = false;
}
