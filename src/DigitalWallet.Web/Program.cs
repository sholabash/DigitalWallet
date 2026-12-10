using DigitalWallet.Web;
using DigitalWallet.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;

// This whole app runs INSIDE the browser (WebAssembly). It has no database and no
// secrets - it only calls the Digital Wallet API over HTTPS, exactly like Postman did.
var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Where the API lives. Read from wwwroot/appsettings.json so it can change per environment.
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7180/";
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });

builder.Services.AddSingleton<AuthState>(); // who is logged in (one per browser tab)
builder.Services.AddScoped<ApiClient>();    // typed wrapper around the API's endpoints

var host = builder.Build();

// Restore the login from the previous visit before the first page is shown,
// so refreshing the page doesn't log you out.
await host.Services.GetRequiredService<AuthState>().LoadAsync();

await host.RunAsync();
