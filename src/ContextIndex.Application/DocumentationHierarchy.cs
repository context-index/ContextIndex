using ContextIndex.Domain;

namespace ContextIndex.Application;

/// <summary>Reconstructs virtual parent/child relationships from Wiki heading numbering.
/// A numbering is not a technical dependency and must never be treated as one.</summary>
public static class DocumentationHierarchy
{
    public static IReadOnlyList<HierarchyNode> Build(IEnumerable<HierarchyDocument> documents)
    {
        var docs = documents.Where(d => !string.IsNullOrWhiteSpace(d.Numbering)).ToArray();
        var lookup = docs.GroupBy(d => (d.ProjectId, d.Numbering!), StringTupleComparer.Instance)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringTupleComparer.Instance);
        return docs.Select(doc =>
        {
            var number = doc.Numbering!;
            var separator = number.LastIndexOf('.');
            var parent = separator < 0 ? null : number[..separator];
            var parentDocs = parent is not null && lookup.TryGetValue((doc.ProjectId, parent), out var list)
                ? list.Select(d => d.Id).ToArray() : [];
            return new HierarchyNode(doc.Id,doc.ProjectId,doc.Path,doc.Title,number,parent,parentDocs,
                parent is not null && parentDocs.Length == 0, parentDocs.Length > 1);
        }).OrderBy(n => n.ProjectId,StringComparer.Ordinal).ThenBy(n => n.Numbering,StringComparer.Ordinal).ToArray();
    }
    private sealed class StringTupleComparer : IEqualityComparer<(string,string)>
    {
        public static readonly StringTupleComparer Instance = new();
        public bool Equals((string,string) left,(string,string) right) =>
            StringComparer.Ordinal.Equals(left.Item1,right.Item1) && StringComparer.Ordinal.Equals(left.Item2,right.Item2);
        public int GetHashCode((string,string) value) => HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(value.Item1),StringComparer.Ordinal.GetHashCode(value.Item2));
    }
}
public sealed record HierarchyNode(string Id, string ProjectId, string Path, string Title, string Numbering,
    string? ParentNumbering, IReadOnlyList<string> ParentDocumentIds, bool MissingParent, bool AmbiguousParent);
