using StrangerThingsLights.BackgroundTaskManagement;
using WLEDClientWebHosting;
using WLEDInterface;

var builder = WebApplication.CreateBuilder(args);

var wledClient = new WledClient(Environment.GetEnvironmentVariable("WledURIBase") ?? "http://127.0.0.1", TimeSpan.FromSeconds(10));
await wledClient.LoadStateAsync();

// Add services to the container.
builder.Services.AddControllersWithViews();

builder.Services.AddSingleton(wledClient);
builder.Services.AddSingleton<IWledClientTaskManager<WledClient>, WledClientTaskManager<WledClient>>();
builder.Services.AddTransient<WledPatterns>();
builder.Services.AddHealthChecks(); // /healthz, used by the Dockerfile's HEALTHCHECK
builder.Services.AddHostedService<WledClientControllingHostedService<WledClient>>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

// HTTPS is the host's choice: set ForceHttps=true (e.g. as an environment variable) to redirect HTTP to HTTPS and send HSTS.
// Off by default, as the app is usually run on a home network over plain HTTP (e.g. in Docker on port 8080).
if (app.Configuration.GetValue<bool>("ForceHttps"))
{
    if (!app.Environment.IsDevelopment())
    {
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
    }
    app.UseHttpsRedirection();
}
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapHealthChecks("/healthz");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
