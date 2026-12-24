namespace VoidChest;

/// <summary>模组配置，保存在 config.json 中。</summary>
public class ModConfig
{
    /// <summary>是否启用虚空箱的清除功能；关闭后虚空箱只当普通箱子使用，不会删除物品。</summary>
    public bool Enabled { get; set; } = true;
}
