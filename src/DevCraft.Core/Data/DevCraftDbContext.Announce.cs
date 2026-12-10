using DevCraft.Core.Announce;

namespace DevCraft.Core.Data;

public partial class DevCraftDbContext
{
    /// <summary>
    /// Who this context's changes come from (WI-140 R5.2). When set it wins over the ambient <see cref="Announce.ChangeScope.Current"/>.
    /// </summary>
    public ChangeScope? ChangeScope { get; set; }
}
