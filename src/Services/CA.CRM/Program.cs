using CA.CRM.Auth;
using CA.CRM.Features.Contacts;
using CA.CRM.Features.Leads;
using CA.DAL;
using CA.Monitor;
using Microsoft.Data.SqlClient;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.CRM");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.CRM.xml");
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.CRM"));
});
builder.Services.AddCaDal();
builder.Services.AddCrmAuth(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();
app.UseArtErpTraceHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseCaTenantContext();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health", Ready).AllowAnonymous();
app.MapGet("/health/ready", Ready).AllowAnonymous();

WinLead.Map(app);
BulkImportContacts.Map(app);

app.MapOpenApi();

app.Run();
Log.CloseAndFlush();

static async Task<IResult> Ready(IConfiguration config, CancellationToken cancellationToken)
{
    var cs = config.GetConnectionString("Default") ?? config.GetConnectionString("Catalog");
    if (string.IsNullOrWhiteSpace(cs))
    {
        return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    try
    {
        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(cancellationToken);
        return Results.Ok(new { status = "ready" });
    }
    catch
    {
        return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

public partial class Program;
