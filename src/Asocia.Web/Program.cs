using Asocia.Web.Modules;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPlatform(builder.Configuration);

builder.Services
    .AddSettings(builder.Configuration)
    .AddEmail(builder.Configuration)
    .AddMembers(builder.Configuration)
    .AddAuth(builder.Configuration)
    .AddFees(builder.Configuration)
    .AddBanking(builder.Configuration);

var app = builder.Build();

await app.UsePlatformAsync();

app.MapSettings()
    .MapEmail()
    .MapMembers()
    .MapAuth()
    .MapFees()
    .MapBanking();

app.Run();

public partial class Program;
