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
    public ValueTask PlayAsync() => PlayAsync(false);
    public ValueTask PlayAsync(bool capture) => InvokeAsync("byggkasino.play", capture);
    public ValueTask PlaySweepAsync() => InvokeAsync("byggkasino.sweep");
    public ValueTask ShuffleAsync() => InvokeAsync("byggkasino.shuffle");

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
