using System.ComponentModel.DataAnnotations.Schema;
using CA.DAL;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CA.DAL.Tests
{
    public sealed class CrudFeatureTests
    {
        private static WebApplication App()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddSingleton<IDataAccess>(new FakeDataAccess());
            return builder.Build();
        }

        [Fact]
        public async Task Maps_domain_crud_with_hooks()
        {
            await using var app = App();
            var routes = app.MapCrudFeatures(typeof(CrudFeatureTests).Assembly, "Sample.Features", "/api/v1/Sample");

            Assert.Equal(["/api/v1/Sample/Order"], routes);
            var patterns = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(s => s.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(e => e.RoutePattern.RawText)
                .ToList();
            Assert.Contains("/api/v1/Sample/Order/aggregate", patterns);
        }

        [Fact]
        public async Task Fails_when_hooks_are_missing()
        {
            await using var app = App();
            var error = Assert.Throws<InvalidOperationException>(() =>
                app.MapCrudFeatures(typeof(CrudFeatureTests).Assembly, "Broken.Features", "/api/v1/Broken"));
            Assert.Contains("BS_Order.Hooks", error.Message);
        }
    }
}

namespace Sample.Features.Order
{
    [Table("dbo.tbl_Sample_Order")]
    public sealed class OrderDto
    {
        public int Id { get; set; }
    }

    [Table("dbo.tbl_Sample_Lookup")]
    public sealed class LookupDto
    {
        public int Id { get; set; }
    }

    public static class BS_Order
    {
        public static readonly CrudHooks<OrderDto> Hooks = new() { AllowAggregate = true };
    }
}

namespace Sample.Features.Report
{
    public static class BS_Report;
}

namespace Broken.Features.Order
{
    [Table("dbo.tbl_Broken_Order")]
    public sealed class OrderDto
    {
        public int Id { get; set; }
    }
}
