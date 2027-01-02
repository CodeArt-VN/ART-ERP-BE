using CA.DAL;

namespace CA.Identity.Features.FeatureAPI;

/// <summary>Business rules for FeatureAPI.</summary>
public static partial class BS_FeatureAPI
{
    /// <summary>CRUD hooks for FeatureAPI.</summary>
    public static readonly CrudHooks<FeatureAPIDto> Hooks = new();
}
