using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public static class CommunityCategoryCatalog
{
    private static readonly IReadOnlyList<CommunityCategory> ModCategories =
    [
        new("worldgen", "世界元素", 406, "worldgen"),
        new("biomes", "生物群系", 407, null),
        new("dimensions", "维度", 410, null),
        new("ores", "矿物与资源", 408, null),
        new("structures", "天然结构", 409, null),
        new("technology", "科技", 412, "technology"),
        new("pipes", "管道与物流", 415, null),
        new("automation", "自动化", 4843, null),
        new("energy", "能源", 417, null),
        new("redstone", "红石", 4558, null),
        new("food", "食物与烹饪", 436, "food"),
        new("agriculture", "农业", 416, null),
        new("game-mechanics", "游戏机制", null, "game-mechanics"),
        new("transportation", "运输", 414, "transportation"),
        new("storage", "仓储", 420, "storage"),
        new("magic", "魔法", 419, "magic"),
        new("adventure", "冒险", 422, "adventure"),
        new("decoration", "装饰", 424, "decoration"),
        new("mobs", "生物", 411, "mobs"),
        new("utility", "实用", 5191, "utility"),
        new("equipment", "装备与工具", 434, "equipment"),
        new("creative", "创造模式", 9026, null),
        new("optimization", "性能优化", 6814, "optimization"),
        new("information", "信息显示", 423, null),
        new("social", "服务器", 435, "social"),
        new("library", "支持库", 421, "library")
    ];

    private static readonly IReadOnlyList<CommunityCategory> GeneralCategories =
    [
        new("adventure", "冒险", null, "adventure"),
        new("decoration", "装饰", null, "decoration"),
        new("optimization", "性能优化", null, "optimization"),
        new("utility", "实用", null, "utility")
    ];

    public static IReadOnlyList<CommunityCategory> For(CommunityResourceType type) => type == CommunityResourceType.Mod ? ModCategories : GeneralCategories;

    public static CommunityCategory? Find(CommunityResourceType type, string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : For(type).FirstOrDefault(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
