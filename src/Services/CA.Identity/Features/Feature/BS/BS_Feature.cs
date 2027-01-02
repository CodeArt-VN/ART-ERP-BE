using CA.DAL;

namespace CA.Identity.Features.Feature;

/// <summary>Business rules for Feature.</summary>
public static partial class BS_Feature
{
    /// <summary>CRUD hooks for Feature.</summary>
    public static readonly CrudHooks<FeatureDto> Hooks = new();
}
