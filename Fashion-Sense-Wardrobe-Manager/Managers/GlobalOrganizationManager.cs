using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FashionSenseWardrobeManager;

internal sealed class GlobalOrganizationManager
{
    private const string GlobalDataKey = "GlobalOutfitOrganization";
    private const string LegacyUniqueId = "NatrollEXE.FashionSenseOutfitPreview";

    private readonly IDataHelper _data;
    private readonly IMonitor _monitor;

    public GlobalOrganizationManager(IDataHelper data, IMonitor monitor)
    {
        _data = data;
        _monitor = monitor;
        MigrateLegacyGlobalData();
    }

    private void MigrateLegacyGlobalData()
    {
        if (_data.ReadGlobalData<GlobalOutfitOrganization>(GlobalDataKey) is not null)
            return;

        string legacyPath = Path.Combine(
            Constants.DataPath,
            ".smapi",
            "mod-data",
            LegacyUniqueId.ToLowerInvariant(),
            $"{GlobalDataKey.ToLowerInvariant()}.json");

        if (!File.Exists(legacyPath))
            return;

        try
        {
            GlobalOutfitOrganization? legacyData = JsonSerializer.Deserialize<GlobalOutfitOrganization>(
                File.ReadAllText(legacyPath));
            if (legacyData is not null)
                _data.WriteGlobalData(GlobalDataKey, legacyData);
        }
        catch (Exception ex)
        {
            _monitor.Log($"Could not migrate legacy global wardrobe organization: {ex.Message}", LogLevel.Warn);
        }
    }

    public void Export(List<OutfitCategory> categories, List<OutfitTag> tags, IEnumerable<string> outfitNames,
        CosmeticShoeManager cosmeticShoes, SweetFarmerSleeveManager sweetFarmer,
        PeachBodyManager peachBody, ElegantFarmerBodyManager elegantFarmer)
    {
        GlobalOutfitOrganization data = new()
        {
            Categories = categories
                .Select(category => new GlobalOutfitCategory
                {
                    Name = category.Name,
                    OutfitNames = CleanOutfitNames(category.OutfitNames)
                })
                .Where(category => !string.IsNullOrWhiteSpace(category.Name))
                .ToList(),

            Tags = tags
                .Select(tag => new GlobalOutfitTag
                {
                    Name = tag.Name,
                    Kind = tag.Kind,
                    OutfitNames = CleanOutfitNames(tag.OutfitNames)
                })
                .Where(tag => !string.IsNullOrWhiteSpace(tag.Name))
                .ToList(),

            BodyStyles = outfitNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => new GlobalOutfitBodyStyle
                {
                    OutfitName = name,
                    CosmeticShoeId = cosmeticShoes.GetShoeId(name),
                    SweetFarmerSleeves = sweetFarmer.Get(name),
                    SweetFarmerSocks = sweetFarmer.GetSocks(name),
                    SweetFarmerShoes = sweetFarmer.GetShoes(name),
                    PeachBodySleeves = peachBody.GetSleeve(name),
                    PeachBodyShoes = peachBody.GetShoes(name),
                    ElegantFarmerSleeves = elegantFarmer.GetSleeve(name),
                    ElegantFarmerShoes = elegantFarmer.GetShoes(name)
                })
                .ToList()
        };

        _data.WriteGlobalData(GlobalDataKey, data);
    }

    public bool TryImportInto(List<OutfitCategory> categories, List<OutfitTag> tags, IEnumerable<string> outfitNames,
        CosmeticShoeManager cosmeticShoes, SweetFarmerSleeveManager sweetFarmer,
        PeachBodyManager peachBody, ElegantFarmerBodyManager elegantFarmer)
    {
        GlobalOutfitOrganization? data = _data.ReadGlobalData<GlobalOutfitOrganization>(GlobalDataKey);

        if (data is null)
            return false;

        foreach (GlobalOutfitCategory importedCategory in data.Categories)
        {
            string name = importedCategory.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            OutfitCategory? category = categories.FirstOrDefault(existing =>
                existing.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (category is null)
            {
                category = new OutfitCategory
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = name,
                    OutfitNames = new List<string>()
                };
                categories.Add(category);
            }

            MergeOutfitNames(category.OutfitNames, importedCategory.OutfitNames);
        }

        foreach (GlobalOutfitTag importedTag in data.Tags)
        {
            string name = importedTag.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            OutfitTag? tag = tags.FirstOrDefault(existing =>
                existing.Kind == importedTag.Kind
                && existing.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (tag is null)
            {
                tag = new OutfitTag
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = name,
                    Kind = importedTag.Kind,
                    OutfitNames = new List<string>()
                };
                tags.Add(tag);
            }

            MergeOutfitNames(tag.OutfitNames, importedTag.OutfitNames);
        }

        // Older organization exports have no body styles. For newer exports,
        // even a missing choice is meaningful: it clears that outfit's choice
        // in the destination save, while unrelated outfits remain untouched.
        HashSet<string> availableOutfits = new(outfitNames, StringComparer.OrdinalIgnoreCase);
        foreach (GlobalOutfitBodyStyle style in data.BodyStyles ?? new())
        {
            if (string.IsNullOrWhiteSpace(style.OutfitName) || !availableOutfits.Contains(style.OutfitName))
                continue;

            // Version 2 had body styles but no CP shoe assignments. Keep the
            // destination's CP color when importing one of those older exports.
            if (data.Version >= 3)
                cosmeticShoes.SetShoe(style.OutfitName, style.CosmeticShoeId);

            sweetFarmer.Set(style.OutfitName, style.SweetFarmerSleeves);
            sweetFarmer.SetSocks(style.OutfitName, style.SweetFarmerSocks);
            sweetFarmer.SetShoes(style.OutfitName, style.SweetFarmerShoes);
            peachBody.SetSleeve(style.OutfitName, style.PeachBodySleeves);
            peachBody.SetShoes(style.OutfitName, style.PeachBodyShoes);
            elegantFarmer.SetSleeve(style.OutfitName, style.ElegantFarmerSleeves);
            elegantFarmer.SetShoes(style.OutfitName, style.ElegantFarmerShoes);
        }

        return true;
    }

    private static List<string> CleanOutfitNames(IEnumerable<string> outfitNames)
    {
        return outfitNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void MergeOutfitNames(List<string> target, IEnumerable<string> source)
    {
        HashSet<string> existing = new(target, StringComparer.OrdinalIgnoreCase);

        foreach (string outfitName in CleanOutfitNames(source))
        {
            if (existing.Add(outfitName))
                target.Add(outfitName);
        }
    }
}

internal sealed class GlobalOutfitOrganization
{
    public int Version { get; set; } = 3;
    public List<GlobalOutfitCategory> Categories { get; set; } = new();
    public List<GlobalOutfitTag> Tags { get; set; } = new();
    public List<GlobalOutfitBodyStyle> BodyStyles { get; set; } = new();
}

internal sealed class GlobalOutfitBodyStyle
{
    public string OutfitName { get; set; } = string.Empty;
    public string? CosmeticShoeId { get; set; }
    public string? SweetFarmerSleeves { get; set; }
    public string? SweetFarmerSocks { get; set; }
    public string? SweetFarmerShoes { get; set; }
    public string? PeachBodySleeves { get; set; }
    public string? PeachBodyShoes { get; set; }
    public string? ElegantFarmerSleeves { get; set; }
    public string? ElegantFarmerShoes { get; set; }
}

internal sealed class GlobalOutfitCategory
{
    public string Name { get; set; } = string.Empty;
    public List<string> OutfitNames { get; set; } = new();
}

internal sealed class GlobalOutfitTag
{
    public string Name { get; set; } = string.Empty;
    public TagKind Kind { get; set; } = TagKind.General;
    public List<string> OutfitNames { get; set; } = new();
}
