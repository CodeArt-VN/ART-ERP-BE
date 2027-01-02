using System.ComponentModel.DataAnnotations.Schema;
using CA.PM.Features.SpaceStatus;

namespace CA.PM.Features.Space;

/// <summary>Extra space fields that are not table columns.</summary>
public partial class SpaceDto
{
    /// <summary>Statuses of this space, from <c>dbo.tbl_PM_SpaceStatus</c>.</summary>
    [NotMapped]
    public List<SpaceStatusDto> SpaceStatus { get; set; } = [];
}
