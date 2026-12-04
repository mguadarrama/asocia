using Asocia.Web.Modules;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPlatform(builder.Configuration);

builder.Services
    .AddAudit(builder.Configuration)
    .AddSettings(builder.Configuration)
    .AddEmail(builder.Configuration)
    .AddMembers(builder.Configuration)
    .AddAuth(builder.Configuration)
    .AddFees(builder.Configuration)
    .AddBanking(builder.Configuration)
    .AddLedger(builder.Configuration)
    .AddApi();

var app = builder.Build();

await app.UsePlatformAsync();

app.MapAudit()
    .MapSettings()
    .MapEmail()
    .MapMembers()
    .MapAuth()
    .MapFees()
    .MapBanking()
    .MapLedger()
    .MapApi();

app.Run();

public partial class Program;
