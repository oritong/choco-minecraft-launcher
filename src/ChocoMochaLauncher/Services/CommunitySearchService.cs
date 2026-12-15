using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class CommunitySearchService
{
    private readonly IReadOnlyList<ICommunityCatalog> _catalogs;

    public CommunitySearchService(params ICommunityCatalog[] catalogs) => _catalogs = catalogs;

    public async Task<CommunitySearchPage> SearchAsync(CommunitySearchRequest request, CancellationToken cancellationToken = default)
    {
        var enabled = _catalogs.Where(catalog => (request.Sources & catalog.Source) != 0 && catalog.IsConfigured).ToArray();
        var calls = enabled.Select(async catalog =>
        {
            try
            {
                var page = await catalog.SearchAsync(request, cancellationToken);
                return (Catalog: catalog, Page: page, Error: (Exception?)null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception) { return (Catalog: catalog, Page: (CommunityProviderSearchPage?)null, Error: exception); }
        }).ToArray();
        var responses = await Task.WhenAll(calls);
        cancellationToken.ThrowIfCancellationRequested();
        var errors = responses.Where(item => item.Error is not null)
            .Select(item => new CommunitySourceError(item.Catalog.Source, item.Error!.Message)).ToArray();
        var successful = responses.Where(item => item.Page is not null).ToArray();
        var sourceTotals = successful.ToDictionary(item => item.Catalog.Source, item => item.Page!.TotalHits);
        if (successful.Length == 0)
            return new CommunitySearchPage([], 0, sourceTotals, errors, false);

        var candidates = successful.SelectMany(response => response.Page!.Projects.Select((project, index) =>
            new Candidate(response.Catalog.Source, project, index + 1))).ToArray();
        var merged = candidates.GroupBy(item => (item.Project.Type, Key: NormalizeKey(item.Project.Slug, item.Project.Title)))
            .Select(group => Merge(group.ToArray()))
            .ToList();
        if (enabled.Length == 1)
            merged = merged.OrderByDescending(item => RankFor(item, enabled[0].Source)).ThenBy(item => item.Project.Title, StringComparer.CurrentCulture).ToList();
        else
            merged = merged.OrderByDescending(item => item.Score).ThenByDescending(item => item.Project.DownloadCount)
                .ThenBy(item => item.Project.Title, StringComparer.CurrentCulture).ToList();

        var projects = merged.Select(item => item.Project).ToArray();
        var offset = Math.Max(0, request.Offset);
        var limit = Math.Clamp(request.Limit, 1, 100);
        var pageProjects = projects.Take(limit).ToArray();
        var totalHits = successful.Sum(item => item.Page!.TotalHits);
        return new CommunitySearchPage(pageProjects, totalHits, sourceTotals, errors, offset + pageProjects.Length < totalHits);
    }

    private static int RankFor(MergedProject project, CommunitySource source) => project.Ranks.TryGetValue(source, out var rank) ? rank : int.MaxValue;

    private static MergedProject Merge(IReadOnlyList<Candidate> candidates)
    {
        var sourceFlags = candidates.Aggregate(CommunitySource.None, (value, item) => value | item.Source);
        var best = candidates.OrderByDescending(item => item.Project.TranslatedTitle is not null)
            .ThenByDescending(item => item.Project.DownloadCount).First().Project;
        var iconUrl = candidates.Select(item => item.Project.IconUrl)
            .FirstOrDefault(url => !string.IsNullOrWhiteSpace(url));
        var sources = candidates.ToDictionary(item => item.Source, item => item.Project);
        var categoryValues = candidates.SelectMany(item => item.Project.Categories).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var labels = candidates.SelectMany(item => item.Project.Categories.Select(value => LabelFor(item.Project.Type, value)))
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.CurrentCulture).Take(2).ToArray();
        var project = new CommunityProjectCard(
            candidates[0].Project.Type + ":" + NormalizeKey(best.Slug, best.Title),
            best.Type,
            best.Title,
            best.TranslatedTitle,
            StripMarkup(best.Description),
            iconUrl,
            best.Author,
            labels.Length == 0 ? ["其他"] : labels,
            candidates.SelectMany(item => item.Project.Loaders).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            candidates.SelectMany(item => item.Project.GameVersions).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            candidates.Sum(item => item.Project.DownloadCount),
            candidates.Max(item => item.Project.UpdatedAt),
            sourceFlags,
            sources.ToDictionary(item => item.Key, item => item.Value.ProjectId),
            sources.ToDictionary(item => item.Key, item => item.Value.Slug));
        var ranks = candidates.ToDictionary(item => item.Source, item => item.Rank);
        var score = candidates.Sum(item => 1d / (60 + item.Rank));
        _ = categoryValues;
        return new MergedProject(project, ranks, score);
    }

    private static string LabelFor(CommunityResourceType type, string value)
    {
        foreach (var category in CommunityCategoryCatalog.For(type))
            if (category.Key.Equals(value, StringComparison.OrdinalIgnoreCase)
                || category.CurseForgeId?.ToString() == value
                || category.ModrinthTag?.Equals(value, StringComparison.OrdinalIgnoreCase) == true)
                return category.DisplayName;
        return string.Empty;
    }

    private static string NormalizeKey(string slug, string title)
    {
        var value = string.IsNullOrWhiteSpace(slug) ? title : slug;
        value = Regex.Replace(value.ToLowerInvariant(), @"(forge|fabric|neoforge)$", string.Empty);
        return Regex.Replace(value, @"[\s\-_\[\]]+", string.Empty);
    }

    private static string? StripMarkup(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var cleaned = Regex.Replace(value, "<[^>]+>", " ");
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    private sealed record Candidate(CommunitySource Source, CommunityProject Project, int Rank);
    private sealed record MergedProject(CommunityProjectCard Project, IReadOnlyDictionary<CommunitySource, int> Ranks, double Score);
}
