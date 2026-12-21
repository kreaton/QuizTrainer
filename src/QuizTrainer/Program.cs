using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using QuizTrainer;
using QuizTrainer.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddSingleton<AppState>();
builder.Services.AddSingleton<Texts>();

var host = builder.Build();

// Start in the saved language, or the browser's when there is a file for it.
try
{
    var codes = Texts.Languages.Select(l => l.Code).ToArray();
    host.Services.GetRequiredService<Texts>().Use(await host.Services.GetRequiredService<IJSRuntime>().InvokeAsync<string>("quizTrainer.startLanguage", [codes]));
}
catch (JSException)
{
    // English, then.
}

await host.RunAsync();
