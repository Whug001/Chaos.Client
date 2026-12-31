#if DEBUG
using Chaos.Client;
using Chaos.DarkAges.Definitions;

namespace Chaos.Client.Systems.TestHook;

public interface ITestHookHost
{
    bool TryResolveKey(string name, out BufferedInputEvent down, out BufferedInputEvent up);
    void Inject(BufferedInputEvent evt);
    void PinMouse(int x, int y);
    UiNode? GetWorldRoot();
    int MeasureText(string text);
    IReadOnlyDictionary<string, object?> GetBaseState();
    void RequestScreenshot(string path, Action<string?> onDone);
    string? ApplyZone(ZoneCommand? command) => "zone requires a world screen";
    string? ApplyBattleworldSample(string page) => "battleworld requires a world screen";
    string? ApplyScoreboard(bool show) => "scoreboard requires a world screen";
    string? ApplyFound(BattleworldFoundKind kind, int slot) => "found requires a world screen";
}
#endif
