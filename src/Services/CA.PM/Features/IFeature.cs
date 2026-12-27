namespace CA.PM.Features;

/// <summary>Marker interface for Vertical Slice features that auto-register endpoints.</summary>
public interface IFeature
{
    /// <summary>Registers this feature's endpoints on the given route builder.</summary>
    static abstract void Map(IEndpointRouteBuilder app);
}
