using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Endpoints;

/// <summary>The <c>offset</c> and <c>length</c> query values of a chunked read.</summary>
internal static class ChunkRange
{
    public static bool TryParse(HttpRequest request, out int offset, out int? length, out string error) =>
        TextRange.TryParse(request.Query["offset"], request.Query["length"], out offset, out length, out error);
}
