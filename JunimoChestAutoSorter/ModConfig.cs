namespace JunimoChestAutoSorter;

/// <summary>模组配置，保存在 config.json 中。</summary>
public class ModConfig
{
    /// <summary>是否启用自动整理。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>铺设的地板/小径（Flooring）是否作为祝尼魔箱与其他箱子之间的连接。</summary>
    public bool UseFloorAsConnector { get; set; } = true;

    /// <summary>每隔多少游戏刻检查一次（60 刻约为 1 秒）。</summary>
    public int CheckIntervalTicks { get; set; } = 60;

    /// <summary>是否在 SMAPI 控制台记录每次移动的物品。</summary>
    public bool LogMovedItems { get; set; } = false;
}
