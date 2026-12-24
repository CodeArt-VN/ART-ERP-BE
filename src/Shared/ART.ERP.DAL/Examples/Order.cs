using System.ComponentModel.DataAnnotations.Schema;

namespace ART.ERP.DAL.Examples;

/// <summary>
/// Sample entity used by <see cref="OrderDalSample"/>.
/// </summary>
public sealed class Order
{
    public int Id { get; set; }

    [Column("CustomerCode")]
    public string CustomerCode { get; set; } = string.Empty;

    public decimal Total { get; set; }

    public DateTime CreatedAt { get; set; }
}
