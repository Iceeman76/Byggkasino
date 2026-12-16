using Byggkasino;
using Byggkasino.Web;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddTransient(_ => new Random());
builder.Services.AddSingleton<Func<int, OpeningDraw>>(_ => static playerCount => OpeningDraw.Draw(playerCount, Random.Shared));
await builder.Build().RunAsync();
