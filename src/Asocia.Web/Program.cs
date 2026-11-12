using System.Globalization;
using System.Reflection;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Configuration;
using Asocia.Web.Modules;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var dataPath = builder.Configuration[$"{AsociaOptions.SectionName}:DataPath"] ?? AsociaOptions.Defaults.DataPath;
var defaultCulture = builder.Configuration[$"{AsociaOptions.SectionName}:DefaultCulture"] ?? AsociaOptions.Defaults.DefaultCulture;

builder.Services.AddRazorPages();
builder.Services.AddLocalization();
builder.Services
    .AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataPath, "keys")));
builder.Services.AddDbContext<AsociaDbContext>(options =>
    options.UseSqlite($"Data Source={Path.Combine(dataPath, "app.db")}"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<DatabaseInitializer>();

builder.Services
    .AddSettings()
    .AddEmail()
    .AddMembers()
    .AddAuth()
    .AddFees()
    .AddBanking();

var app = builder.Build();

var supportedCultures = new[] { new CultureInfo("es"), new CultureInfo("ca") };
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(defaultCulture),
    SupportedCultures = supportedCultures,
    SupportedUICultures = supportedCultures,
});

app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();

app.MapSettings()
    .MapEmail()
    .MapMembers()
    .MapAuth()
    .MapFees()
    .MapBanking();

using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
    var version = Assembly
        .GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
    await initializer.InitializeAsync(db, dataPath, version);
}

app.Run();

public partial class Program;
