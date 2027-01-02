using CA.DAL;

namespace CA.Identity.Features.APICollection;

/// <summary>Business rules for APICollection.</summary>
public static partial class BS_APICollection
{
    /// <summary>CRUD hooks for APICollection.</summary>
    public static readonly CrudHooks<APICollectionDto> Hooks = new();
}
