#region
using Chaos.Client.Collections;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.Systems;
#endregion

namespace Chaos.Client.Screens;

internal enum TravelAction
{
    Wait,
    Replace,
    Resume,
    Login
}

internal sealed class WorldTravel : IDisposable
{
    private readonly ConnectionManager Connection;
    private readonly TimeProvider Clock;
    private readonly bool Visiting;
    private long Started;
    private long LastProgress;
    private bool PendingSwitch;
    private bool Disposed;

    internal bool Active { get; private set; }
    internal bool EntryComplete { get; private set; }
    internal string ServerName => Visiting ? string.Empty : Connection.ServerName;

    internal WorldTravel(ConnectionManager connection, TimeProvider clock)
    {
        Connection = connection;
        Clock = clock;
        //The outgoing screen still owns its saves after the connection changes destination.
        Visiting = connection.IsVisiting;
        Connection.OnRedirectReceived += Redirect;
        Connection.OnWorldEntryComplete += Complete;
        Connection.EntryProgress += Progress;
    }

    internal void Activate() => AvatarCapture.Visiting = Visiting;

    internal string SettingsName(string name)
    {
        if (!Visiting)
            return name;

        //A visited world controls display names, but must never choose a settings path.
        var loginName = Connection.AislingName;

        return Path.Combine(".visits", IsPlainFileName(loginName) ? loginName : "Visitor");
    }

    //Windows rules on every system, so a character keeps the same folder name everywhere.
    private static bool IsPlainFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name.Any(char.IsControl)
            || (name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            || name.EndsWith('.')
            || name.EndsWith(' '))
            return false;

        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();

        return stem is not ("CON" or "PRN" or "AUX" or "NUL")
               && !((stem.Length == 4) && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]));
    }

    private void Redirect(RedirectInfo redirect)
    {
        if (redirect.TargetState != ConnectionState.World)
            return;

        LastProgress = Clock.GetTimestamp();

        //Servers that keep redirecting to each other share one deadline.
        if (!Active)
            Started = LastProgress;

        Active = PendingSwitch = true;
        EntryComplete = false;
    }

    private void Complete() => EntryComplete = true;

    private void Progress() => LastProgress = Clock.GetTimestamp();

    internal WorldTravel Replacement()
        => new(Connection, Clock) { Active = true, Started = Started, LastProgress = LastProgress };

    internal TravelAction Step(bool mapReady)
    {
        if (Clock.GetElapsedTime(Started) >= TimeSpan.FromMinutes(2)
            || Clock.GetElapsedTime(LastProgress) >= TimeSpan.FromSeconds(30))
            return TravelAction.Login;

        if (Connection.IsRedirecting)
            return TravelAction.Wait;

        if (Connection.State != ConnectionState.World)
            return TravelAction.Login;

        if (PendingSwitch)
            return TravelAction.Replace;

        if (!EntryComplete || !mapReady)
            return TravelAction.Wait;

        Active = false;

        return TravelAction.Resume;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Disposed)
            return;

        Disposed = true;
        Connection.OnRedirectReceived -= Redirect;
        Connection.OnWorldEntryComplete -= Complete;
        Connection.EntryProgress -= Progress;
        WorldState.ResetAll();
        AvatarCapture.Visiting = false;
    }
}
