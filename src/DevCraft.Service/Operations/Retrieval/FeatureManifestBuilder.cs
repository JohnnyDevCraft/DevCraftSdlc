using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Retrieval;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// Builds the Feature Resource Manifest from a resource set (WI-132 R1): short text inline, long text as required
/// references, every collection item a reference, and as many first-page items as fit the response budget. Later
/// pages are bound to the manifest revision.
/// </summary>
public static class FeatureManifestBuilder
{
    /// <summary>The reading rules every manifest repeats, so stored and custom personas get them too (R4.1, R4.2).</summary>
    public const string ReadingRules =
        "Read every item of every required collection, following each collection's next URL to the end. Retrieve each required " +
        "resource in full, one at a time, by its url (large ones come in chunks: follow next until complete). Use the URLs given; " +
        "never build paths. Page links.logIndex for any other history. When you work for a run, acknowledge what you read " +
        "(links.acknowledge) and read this manifest again before you complete; if its revision changed, handle the new or changed " +
        "required resources. If you cannot obtain required information, block with the reason instead of reporting success.";

    public sealed record Built(FeatureManifest Manifest, IReadOnlyDictionary<string, IReadOnlyList<ResourceReference>> Collections);

    /// <summary>Every collection's full reference list, in manifest order.</summary>
    public static Dictionary<string, IReadOnlyList<ResourceReference>> Collections(FeatureResourceSet set, RetrievalUrls urls)
    {
        var collections = FeatureResourceSet.CollectionOrder.ToDictionary(name => name, _ => (IReadOnlyList<ResourceReference>)[]);
        collections["requiredLogs"] = set.RequiredLogs
            .Select(l => new ResourceReference(l.Id.ToString(), l.Name, "log", true, urls.Log(l.Id), l.ContentLength, l.Revision, l.Timestamp, l.Preview))
            .ToList();
        foreach (var group in set.Resources.Where(r => r.Collection is not null).GroupBy(r => r.Collection!))
        {
            collections[group.Key] = group.Select(r => Reference(r, urls)).ToList();
        }

        return collections;
    }

    public static ResourceReference Reference(FeatureResource resource, RetrievalUrls urls) =>
        new(resource.Id, resource.Name, resource.Type, true, urls.Resource(resource.Id), resource.Text.Length, ContentRevision.Of(resource.Text), resource.Timestamp);

    /// <summary>The revision: a hash over the metadata and every reference's ID and revision, in order (R1.1).</summary>
    public static string Revision(FeatureResourceSet set, IReadOnlyDictionary<string, IReadOnlyList<ResourceReference>> collections)
    {
        var f = set.Feature;
        var parts = new List<string>
        {
            $"schema={FeatureManifest.CurrentSchemaVersion}", $"status={f.Status}", $"iteration={f.Iteration}", $"name={f.Name}",
            $"branch={f.Branch}", $"pr={f.PullRequestUrl}", $"repo={f.RepoId}", $"wi={f.WorkItem.Name}|{f.WorkItem.TitleId}|{f.WorkItem.ExternalUrl}",
            $"project={f.Project.Name}|{f.Project.RemoteRepoUrl}", $"run={set.Run?.Id}",
        };
        parts.AddRange(set.Resources.Where(r => r.Collection is null).Select(r => $"{r.Id}={ContentRevision.Of(r.Text)}"));
        parts.AddRange(set.Siblings.Select(s => $"sibling={s.Id}|{s.Name}|{s.Status}"));
        parts.AddRange(set.RequiredLogs.Where(l => l.Resolved).Select(l => $"resolved={l.Id}")); // a resolution changes the revision (R3.11)
        foreach (var (name, items) in collections)
        {
            parts.Add($"[{name}]");
            parts.AddRange(items.Select(i => $"{i.Id}={i.Revision}"));
        }

        return ContentRevision.Of(string.Join("\n", parts));
    }

    public static string CursorOwner(Guid featureId, string collection, Guid? runId) => $"{featureId:N}:{collection}:{runId:N}";

    public static FeatureManifest Build(FeatureResourceSet set, RetrievalUrls urls)
    {
        var collections = Collections(set, urls);
        var revision = Revision(set, collections);
        var f = set.Feature;
        var wi = f.WorkItem;
        var p = f.Project;
        TextField Field(string id) => Inline(set.Find(id)!, urls);
        var feature = new ManifestFeature(f.Id, f.Name, Field(FeatureResourceSet.FeatureField(f.Id, "description")), f.Status, f.Iteration, f.Branch, f.PullRequestUrl,
            f.Repo is null ? null : WorkingCopyAllocator.PathOf(f.Repo), f.ProjectId, f.WorkItemId);
        var workItem = new ManifestWorkItem(wi.Id, wi.Number, wi.TitleId, wi.Name,
            Field(FeatureResourceSet.WorkItemField(wi.Id, "description")),
            Field(FeatureResourceSet.WorkItemField(wi.Id, "repoSteps")),
            Field(FeatureResourceSet.WorkItemField(wi.Id, "acceptanceCriteria")),
            wi.System, wi.ExternalId, wi.ExternalUrl);
        var project = new ManifestProject(p.Id, p.Name, Field(FeatureResourceSet.ProjectField(p.Id, "description")), p.RemoteRepoUrl);
        var siblings = set.Siblings.Select(s => new ManifestSibling(s.Id, s.Name, s.Status, s.ProjectId, s.Project)).ToList();
        var links = new ManifestLinks(urls.Manifest, urls.LogIndex, set.Run is null ? null : $"/api/runs/{set.Run.Id}/acknowledge");

        // Start with every collection empty and pointing at its first page, then fill first pages while the whole
        // manifest still fits the budget (R1.7).
        var pages = FeatureResourceSet.CollectionOrder.Select(name => Empty(name, collections[name], revision, set, urls)).ToList();
        FeatureManifest Compose() => new(FeatureManifest.CurrentSchemaVersion, revision, set.Run?.Id, ReadingRules, feature, workItem, project, siblings, pages.ToList(), links);
        for (var i = 0; i < pages.Count; i++)
        {
            var name = pages[i].Name;
            var items = collections[name];
            if (items.Count == 0)
            {
                continue;
            }

            var index = i;
            var page = CollectionPager.Page(items, chosen =>
            {
                pages[index] = Page(name, items, chosen, revision, set, urls);
                return RetrievalJson.Serialize(Compose());
            }, shrink: item => item with { Preview = null });
            pages[i] = Page(name, items, page.Items, revision, set, urls);
            if (!ResponseBudget.Fits(RetrievalJson.Serialize(Compose())))
            {
                pages[i] = Empty(name, items, revision, set, urls);
            }
        }

        return Compose();
    }

    private static ManifestCollection Empty(string name, IReadOnlyList<ResourceReference> items, string revision, FeatureResourceSet set, RetrievalUrls urls) =>
        Page(name, items, [], revision, set, urls);

    private static ManifestCollection Page(string name, IReadOnlyList<ResourceReference> items, IReadOnlyList<ResourceReference> chosen, string revision, FeatureResourceSet set, RetrievalUrls urls)
    {
        var remaining = items.Count - chosen.Count;
        var next = remaining > 0
            ? urls.Collection(name, new RetrievalCursor(CursorOwner(set.Feature.Id, name, set.Run?.Id), revision, chosen.Count).Encode())
            : null;
        return new ManifestCollection(name, true, items.Count, remaining, next, chosen);
    }

    /// <summary>A later page of one collection, from the cursor's position.</summary>
    public static ManifestCollectionPage CollectionPage(string name, IReadOnlyList<ResourceReference> items, int position, string revision, FeatureResourceSet set, RetrievalUrls urls)
    {
        var rest = items.Skip(position).ToList();
        ManifestCollectionPage Compose(IReadOnlyList<ResourceReference> chosen)
        {
            var remaining = rest.Count - chosen.Count;
            var next = remaining > 0
                ? urls.Collection(name, new RetrievalCursor(CursorOwner(set.Feature.Id, name, set.Run?.Id), revision, position + chosen.Count).Encode())
                : null;
            return new ManifestCollectionPage(name, revision, items.Count, remaining, next, chosen);
        }

        var page = CollectionPager.Page(rest, chosen => RetrievalJson.Serialize(Compose(chosen)), shrink: item => item with { Preview = null });
        return Compose(page.Items);
    }

    /// <summary>
    /// Inline when short (D4: at most 2,000 characters, and small once escaped), otherwise a required reference (R1.4).
    /// </summary>
    private static TextField Inline(FeatureResource resource, RetrievalUrls urls)
    {
        var text = resource.Text;
        var small = text.Length <= ResponseBudget.InlineTextThreshold && ResponseBudget.McpSize(RetrievalJson.Serialize(text)) <= ResponseBudget.McpEnvelopeAllowanceBytes + 4 * ResponseBudget.InlineTextThreshold;
        return small ? new TextField(text) : new TextField(null, Reference(resource, urls));
    }
}
