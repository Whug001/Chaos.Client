#region
using Chaos.Client.Collections;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Chaos.Client.Screens;
#endregion

namespace Chaos.Client.Tests;

[NotInParallel]
public sealed class WorldTransferTests
{
    [Test]
    [Arguments(ConnectionState.Disconnected, ConnectionState.Login)]
    [Arguments(ConnectionState.Connecting, ConnectionState.Login)]
    [Arguments(ConnectionState.Lobby, ConnectionState.Login)]
    [Arguments(ConnectionState.Login, ConnectionState.World)]
    [Arguments(ConnectionState.World, ConnectionState.World)]
    public void Only_the_exact_login_name_returns_a_world_to_login(ConnectionState source, ConnectionState other)
    {
        ConnectionManager.RedirectTarget(source, "Login").Should().Be(
            source == ConnectionState.Login ? ConnectionState.World : ConnectionState.Login);

        foreach (var name in new[] { "Rowan", "login", "Login ", "" })
            ConnectionManager.RedirectTarget(source, name).Should().Be(other);
    }

    [Test]
    public void Transfer_replaces_the_source_before_waiting_for_entry_and_map_data()
    {
        WorldScreen.TravelStep(ConnectionState.World, TimeSpan.Zero, true, true, true)
                   .Should().Be(WorldScreen.TravelAction.Replace);
        WorldScreen.TravelStep(ConnectionState.World, TimeSpan.Zero, false, false, true)
                   .Should().Be(WorldScreen.TravelAction.Wait);
        WorldScreen.TravelStep(ConnectionState.World, TimeSpan.Zero, false, true, false)
                   .Should().Be(WorldScreen.TravelAction.Wait);
        WorldScreen.TravelStep(ConnectionState.World, TimeSpan.Zero, false, true, true)
                   .Should().Be(WorldScreen.TravelAction.Resume);
    }

    [Test]
    public void A_closed_or_silent_destination_returns_to_login()
    {
        WorldScreen.TravelStep(ConnectionState.Disconnected, TimeSpan.Zero, true, false, false)
                   .Should().Be(WorldScreen.TravelAction.Login);
        WorldScreen.TravelStep(ConnectionState.World, TimeSpan.FromSeconds(30), false, false, false)
                   .Should().Be(WorldScreen.TravelAction.Login);
    }

    [Test]
    public void World_unload_clears_the_player_and_inventory_before_ids_are_reused()
    {
        WorldState.PlayerEntityId = 5;
        WorldState.PlayerName = "Rowan";
        WorldState.AddOrUpdateAisling(new DisplayAislingArgs { Id = 5, Name = "Rowan" });
        WorldState.Inventory.SetGold(500);

        WorldState.ResetAll();

        WorldState.GetEntity(5).Should().BeNull();
        WorldState.PlayerEntityId.Should().Be(0);
        WorldState.PlayerName.Should().BeEmpty();
        WorldState.Inventory.Gold.Should().Be(0);
    }
}
