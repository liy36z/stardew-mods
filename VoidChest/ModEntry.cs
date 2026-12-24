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
    internal const string TextureAssetName = "VoidChest/Texture";

    /// <summary>按原版木箱贴图重新配色生成的虚空箱贴图（16x32 一帧，共 6 帧）。</summary>
    private Texture2D voidChestTexture;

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
        helper.Events.Content.AssetsInvalidated += OnAssetsInvalidated;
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
            // 用原版木箱贴图重新配色的方式生成虚空箱贴图，保持与原版箱子一致的造型和开盖动画
            e.LoadFrom(() => GetVoidChestTexture(), AssetLoadPriority.Exclusive);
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
                    Description = "紫色魔法外观、只有一个格子，放进去的任何物品都会被立刻清除（包括无法出售的物品）。它是独立物品，不会与 Automate 等自动化模组连接。",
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
    // 虚空箱贴图：复用原版木箱的 6 帧造型，按亮度重新映射成魔法紫色系
    // ------------------------------------------------------------------

    private void OnAssetsInvalidated(object sender, AssetsInvalidatedEventArgs e)
    {
        foreach (IAssetName name in e.NamesWithoutLocale)
        {
            if (name.IsEquivalentTo(TextureAssetName) || name.IsEquivalentTo("TileSheets/Craftables"))
            {
                voidChestTexture = null;
                break;
            }
        }
    }

    private Texture2D GetVoidChestTexture()
    {
        if (voidChestTexture != null && !voidChestTexture.IsDisposed)
            return voidChestTexture;

        // 原版大件物品贴图集；木箱 6 帧的索引为 130~135（130 关闭/图标，131 盖子起始帧，132~135 开盖动画）
        Texture2D source = Helper.GameContent.Load<Texture2D>("TileSheets/Craftables");
        const int sourceIndex = 130;
        const int frameCount = 6;
        const int frameWidth = 16;
        const int frameHeight = 32;

        Color[][] frames = new Color[frameCount][];
        float minLum = float.MaxValue;
        float maxLum = float.MinValue;

        for (int frame = 0; frame < frameCount; frame++)
        {
            int index = sourceIndex + frame;
            // 与原版 Object.getSourceRectForBigCraftable(texture, index) 相同的取帧公式
            Rectangle rect = new Rectangle(
                index % (source.Width / frameWidth) * frameWidth,
                index * frameWidth / source.Width * frameHeight,
                frameWidth,
                frameHeight
            );

            Color[] pixels = new Color[frameWidth * frameHeight];
            source.GetData(0, rect, pixels, 0, pixels.Length);
            frames[frame] = pixels;

            foreach (Color c in pixels)
            {
                if (c.A == 0)
                    continue;

                float lum = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
                if (lum < minLum)
                    minLum = lum;
                if (lum > maxLum)
                    maxLum = lum;
            }
        }

        float range = Math.Max(0.001f, maxLum - minLum);
        int frameSize = frameWidth * frameHeight;
        Color[] result = new Color[frameSize * frameCount];

        for (int frame = 0; frame < frameCount; frame++)
        {
            Color[] sourceFrame = frames[frame];
            Color[] mappedFrame = new Color[frameSize];

            for (int i = 0; i < sourceFrame.Length; i++)
            {
                Color c = sourceFrame[i];
                if (c.A == 0)
                {
                    mappedFrame[i] = Color.Transparent;
                    continue;
                }

                float lum = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
                float t = Math.Clamp((lum - minLum) / range, 0f, 1f);
                Color mapped = MapMagicPalette(t);
                mapped.A = c.A;
                mappedFrame[i] = mapped;
            }

            ApplyMagicGlow(sourceFrame, mappedFrame, frame, frameWidth, frameHeight);
            Array.Copy(mappedFrame, 0, result, frame * frameSize, frameSize);
        }

        Texture2D texture = new Texture2D(source.GraphicsDevice, frameWidth, frameHeight * frameCount);
        texture.SetData(result);
        voidChestTexture = texture;
        return texture;
    }

    /// <summary>把 0~1 的亮度映射到魔法色板：深靛蓝 → 魔法紫 → 亮紫 → 冰蓝白。</summary>
    private static Color MapMagicPalette(float t)
    {
        (float pos, Color color)[] stops =
        {
            (0.00f, new Color(14, 10, 40)),
            (0.20f, new Color(38, 24, 100)),
            (0.45f, new Color(82, 54, 188)),
            (0.68f, new Color(132, 98, 255)),
            (0.84f, new Color(152, 198, 255)),
            (1.00f, new Color(232, 250, 255)),
        };

        for (int i = 1; i < stops.Length; i++)
        {
            if (t <= stops[i].pos)
            {
                float span = stops[i].pos - stops[i - 1].pos;
                float local = span <= 0f ? 0f : (t - stops[i - 1].pos) / span;
                Color a = stops[i - 1].color;
                Color b = stops[i].color;
                return new Color(
                    (int)Math.Round(a.R + (b.R - a.R) * local),
                    (int)Math.Round(a.G + (b.G - a.G) * local),
                    (int)Math.Round(a.B + (b.B - a.B) * local),
                    255
                );
            }
        }

        return stops[stops.Length - 1].color;
    }

    /// <summary>
    /// 在重新配色的原版箱子上叠加魔法光效果：
    /// 轮廓亮边、亮部冷光、箱体外围半透明光晕、箱子上方的小星芒（开盖帧更多更亮）。
    /// </summary>
    private static void ApplyMagicGlow(Color[] source, Color[] mapped, int frameIndex, int width, int height)
    {
        bool isOpen = frameIndex >= 2;
        Color edgeGlow = new Color(176, 236, 255);
        Color highlightGlow = new Color(206, 244, 255);
        Color auraNear = new Color(148, 208, 255);
        Color auraFar = new Color(122, 120, 255);
        Color starColor = new Color(240, 253, 255);

        bool IsOpaque(int px, int py)
        {
            return px >= 0 && px < width && py >= 0 && py < height && source[py * width + px].A > 0;
        }

        int minX = width, maxX = -1, minY = height, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (!IsOpaque(x, y))
                    continue;

                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;

                Color color = mapped[i];
                bool boundary = !IsOpaque(x - 1, y) || !IsOpaque(x + 1, y) || !IsOpaque(x, y - 1) || !IsOpaque(x, y + 1);
                if (boundary)
                    color = Blend(color, edgeGlow, isOpen ? 0.66f : 0.46f);

                Color src = source[i];
                float lum = (0.299f * src.R + 0.587f * src.G + 0.114f * src.B) / 255f;
                if (lum > 0.55f)
                {
                    float factor = (isOpen ? 0.55f : 0.34f) * Math.Clamp((lum - 0.5f) * 2.4f, 0f, 1f);
                    color = Blend(color, highlightGlow, factor);
                }

                mapped[i] = color;
            }
        }

        // 箱体外围两圈半透明魔法光晕
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (IsOpaque(x, y))
                    continue;

                int best = 99;
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        if (IsOpaque(x + dx, y + dy))
                        {
                            int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                            if (dist < best)
                                best = dist;
                        }
                    }
                }

                if (best == 1)
                {
                    Color glow = auraNear;
                    glow.A = (byte)(isOpen ? 160 : 120);
                    mapped[i] = glow;
                }
                else if (best == 2)
                {
                    Color glow = auraFar;
                    glow.A = (byte)(isOpen ? 90 : 60);
                    mapped[i] = glow;
                }
            }
        }

        // 箱子上方的小星芒
        if (maxX < 0)
            return;

        int centerX = (minX + maxX) / 2;
        int starY = minY - 3;
        var positions = new List<Point>
        {
            new Point(centerX, starY),
        };
        if (isOpen)
        {
            positions.Add(new Point(centerX - 4, starY + 1));
            positions.Add(new Point(centerX + 4, starY + 1));
        }
        if (frameIndex >= 4)
        {
            positions.Add(new Point(centerX - 2, starY - 2));
            positions.Add(new Point(centerX + 3, starY - 1));
        }

        foreach (Point p in positions)
        {
            if (p.X < 0 || p.X >= width || p.Y < 0 || p.Y >= height)
                continue;
            if (IsOpaque(p.X, p.Y))
                continue;

            mapped[p.Y * width + p.X] = starColor;
            PutStarArm(source, mapped, p.X - 1, p.Y, width, height, 150);
            PutStarArm(source, mapped, p.X + 1, p.Y, width, height, 150);
            PutStarArm(source, mapped, p.X, p.Y - 1, width, height, 150);
            PutStarArm(source, mapped, p.X, p.Y + 1, width, height, 150);
        }
    }

    private static void PutStarArm(Color[] source, Color[] mapped, int x, int y, int width, int height, byte alpha)
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
            return;

        int i = y * width + x;
        if (source[i].A > 0)
            return;

        mapped[i] = new Color((byte)210, (byte)244, (byte)255, alpha);
    }

    private static Color Blend(Color from, Color to, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return new Color(
            (int)Math.Round(from.R + (to.R - from.R) * amount),
            (int)Math.Round(from.G + (to.G - from.G) * amount),
            (int)Math.Round(from.B + (to.B - from.B) * amount),
            (int)from.A
        );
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
        // 在主线程提前生成贴图，避免首次请求时出错
        try
        {
            GetVoidChestTexture();
        }
        catch (Exception ex)
        {
            Monitor.Log($"生成虚空箱贴图失败：{ex.Message}", LogLevel.Warn);
        }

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
