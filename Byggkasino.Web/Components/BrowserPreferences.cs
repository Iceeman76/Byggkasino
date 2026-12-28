using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Byggkasino.Web.Components;

internal sealed class BrowserPreferences(IJSRuntime javaScript)
{
    public async ValueTask<string?> GetAsync(string key)
    {
        try
        {
            return await javaScript.InvokeAsync<string?>("byggkasino.get", key);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public ValueTask SaveAsync(string key, string value) => InvokeAsync("byggkasino.save", key, value);

    public async ValueTask<GameSpeed> GetGameSpeedAsync() => (await GetAsync("game-speed")) switch
    {
        nameof(GameSpeed.Slow) => GameSpeed.Slow,
        nameof(GameSpeed.Fast) => GameSpeed.Fast,
        nameof(GameSpeed.Direct) => GameSpeed.Direct,
        null when await GetAsync("turbo") is "true" => GameSpeed.Fast,
        _ => GameSpeed.Normal
    };

    public ValueTask SaveGameSpeedAsync(GameSpeed speed) => SaveAsync("game-speed", speed.ToString());
    public async ValueTask<PlayMode> GetPlayModeAsync() => (await GetAsync("play-mode")) switch
    {
        nameof(PlayMode.Coach) => PlayMode.Coach,
        nameof(PlayMode.Tips) => PlayMode.Tips,
        _ => PlayMode.Competition
    };

    public ValueTask SavePlayModeAsync(PlayMode mode) => SaveAsync("play-mode", mode.ToString());
    public ValueTask PlayAsync() => PlayAsync(false);
    public ValueTask PlayAsync(bool capture) => InvokeAsync("byggkasino.play", capture);
    public ValueTask PlaySweepAsync() => InvokeAsync("byggkasino.sweep");
    public ValueTask ShuffleAsync() => InvokeAsync("byggkasino.shuffle");
    public ValueTask DealAsync(ElementReference table, GameSpeed speed) => InvokeAsync("byggkasino.deal", table, speed.ToString());
    public ValueTask RegisterBoardDropAsync(DotNetObjectReference<GameTable> component) => InvokeAsync("byggkasino.registerBoardDrop", component);

    private async ValueTask InvokeAsync(string identifier, params object?[] arguments)
    {
        try
        {
            await javaScript.InvokeVoidAsync(identifier, arguments);
        }
        catch (JSException)
        {
        }
    }
}
