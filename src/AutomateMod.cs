using System;
using System.Collections.Generic;
using GameHub.ModRuntime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using SObject = StardewValley.Object;

namespace GameHub.Stardew.Automate;

/// <summary>
/// GameHub Mod entrypoint for Automate (Stardew Valley 1.6.15).
/// Zero SMAPI dependencies — implements GameHub.ModRuntime.IGameHubMod directly.
/// </summary>
public sealed class AutomateMod : IGameHubMod
{
    private IGameHubHost _host = null!;
    private AutomateConfig _config = new();
    private GhButton _overlayButton = GhButton.U;

    private bool _showOverlay;
    private int _elapsedSeconds;
    private List<MachineGroup> _currentLocationGroups = new();
    private string _cachedLocationKey = "";

    public void Initialize(IGameHubHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ModI18n.Initialize(host.ModDirectory);
        LoadConfig();

        _host.Events.OneSecondUpdateTicked += OnOneSecondUpdateTicked;
        _host.Events.UpdateTicked += OnUpdateTicked;
        _host.Events.ButtonPressed += OnButtonPressed;
        _host.Events.RenderedWorld += OnRenderedWorld;
        _host.Events.RenderedHud += OnRenderedHud;
        _host.Events.Warped += OnWarped;
        _host.Events.ReturnedToTitle += OnReturnedToTitle;

        RegisterConsoleCommands();
        _host.Log.Info($"Automate initialized (Interval={_config.AutomationIntervalTicks} ticks, OverlayKey={_overlayButton}, ConnectViaPaths={_config.ConnectViaPaths}, AllLocations={_config.EnableInAllLocations}).");
    }

    public void Shutdown()
    {
        _showOverlay = false;
        _currentLocationGroups.Clear();
        _cachedLocationKey = "";

        if (_host != null)
        {
            _host.Events.OneSecondUpdateTicked -= OnOneSecondUpdateTicked;
            _host.Events.UpdateTicked -= OnUpdateTicked;
            _host.Events.ButtonPressed -= OnButtonPressed;
            _host.Events.RenderedWorld -= OnRenderedWorld;
            _host.Events.RenderedHud -= OnRenderedHud;
            _host.Events.Warped -= OnWarped;
            _host.Events.ReturnedToTitle -= OnReturnedToTitle;
        }
    }

    private void LoadConfig()
    {
        try
        {
            _config = _host.Config.Read<AutomateConfig>() ?? new AutomateConfig();
        }
        catch (Exception ex)
        {
            _host.Log.Warn($"Failed to read config.json, using defaults: {ex.Message}");
            _config = new AutomateConfig();
        }

        _config.AutomationIntervalTicks = Math.Clamp(_config.AutomationIntervalTicks, 10, 3600);
        _config.ConnectorFloorIds ??= new List<string>();

        if (!Enum.TryParse(_config.OverlayKey, ignoreCase: true, out _overlayButton) || _overlayButton == GhButton.None)
            _overlayButton = GhButton.U;

        try
        {
            _host.Config.Write(_config);
        }
        catch (Exception ex)
        {
            _host.Log.Warn($"Could not persist config.json: {ex.Message}");
        }
    }

    private void RegisterConsoleCommands()
    {
        _host.Console.RegisterCommand(
            "automate_summary",
            "Print a summary of connected machine groups across all locations.",
            (_, _) =>
            {
                if (!Game1.hasLoadedGame || Game1.player == null)
                {
                    _host.Log.Info("Load a save first to inspect machine groups.");
                    return;
                }

                int totalLocations = 0;
                int activeGroups = 0;
                int automatedMachines = 0;
                int disconnectedMachines = 0;

                Utility.ForEachLocation(loc =>
                {
                    totalLocations++;
                    List<MachineGroup> groups = MachineGroupScanner.ScanLocation(loc, _config);
                    for (int i = 0; i < groups.Count; i++)
                    {
                        if (groups[i].IsAutomated)
                        {
                            activeGroups++;
                            automatedMachines += groups[i].Machines.Count;
                        }
                        else
                        {
                            disconnectedMachines += groups[i].Machines.Count;
                        }
                    }
                    return true;
                }, includeInteriors: true, includeGenerated: false);

                _host.Log.Info($"Automate summary: {totalLocations} locations scanned, {activeGroups} active groups, {automatedMachines} automated machines, {disconnectedMachines} disconnected machines.");
            });

        _host.Console.RegisterCommand(
            "automate_overlay",
            "Toggle the visual Automate machine-group overlay.",
            (_, _) =>
            {
                if (!IsWorldReady())
                {
                    _host.Log.Info("Load a save first to toggle the Automate overlay.");
                    return;
                }
                ToggleOverlay();
            });
    }

    private void OnOneSecondUpdateTicked(object? sender, GhUpdateTickedEventArgs e)
    {
        if (!IsAutomationReady())
            return;

        // Sub-second intervals are driven by OnUpdateTicked instead.
        if (_config.AutomationIntervalTicks < 60)
            return;

        int intervalSeconds = Math.Max(1, (int)Math.Round(_config.AutomationIntervalTicks / 60.0));
        _elapsedSeconds++;
        if (_elapsedSeconds < intervalSeconds)
            return;

        _elapsedSeconds = 0;
        RunAutomationCycle();
    }

    private void OnUpdateTicked(object? sender, GhUpdateTickedEventArgs e)
    {
        if (_config.AutomationIntervalTicks >= 60)
            return;

        if (!IsAutomationReady())
            return;

        uint interval = (uint)Math.Max(10, _config.AutomationIntervalTicks);
        if (!e.IsMultipleOf(interval))
            return;

        RunAutomationCycle();
    }

    private void RunAutomationCycle()
    {
        Farmer player = Game1.player;
        GameLocation? currentLoc = Game1.currentLocation;

        try
        {
            if (_config.EnableInAllLocations)
            {
                Utility.ForEachLocation(loc =>
                {
                    ProcessLocation(loc, player, isCurrentLocation: ReferenceEquals(loc, currentLoc));
                    return true;
                }, includeInteriors: true, includeGenerated: false);
            }
            else if (currentLoc != null)
            {
                ProcessLocation(currentLoc, player, isCurrentLocation: true);
            }
        }
        catch (Exception ex)
        {
            _host.Log.Error("Error during Automate cycle", ex);
        }
    }

    private void ProcessLocation(GameLocation location, Farmer player, bool isCurrentLocation)
    {
        List<MachineGroup> groups = MachineGroupScanner.ScanLocation(location, _config);

        if (isCurrentLocation)
        {
            _currentLocationGroups = groups;
            _cachedLocationKey = location.NameOrUniqueName ?? location.Name ?? "";
        }

        // Only the host mutates machines in multiplayer to prevent desync.
        if (!Game1.IsMasterGame)
            return;

        for (int i = 0; i < groups.Count; i++)
        {
            MachineGroup group = groups[i];
            if (group.IsAutomated)
            {
                MachineAutomation.ProcessGroup(group, player, _config);
            }
        }
    }

    private void OnButtonPressed(object? sender, GhButtonEventArgs e)
    {
        if (!IsWorldReady())
            return;

        if (e.Button != _overlayButton)
            return;

        _host.Input.Suppress(e.Button);
        ToggleOverlay();
    }

    private void ToggleOverlay()
    {
        _showOverlay = !_showOverlay;

        if (_showOverlay && Game1.currentLocation != null)
        {
            _currentLocationGroups = MachineGroupScanner.ScanLocation(Game1.currentLocation, _config);
            _cachedLocationKey = Game1.currentLocation.NameOrUniqueName ?? Game1.currentLocation.Name ?? "";
        }

        string message = _showOverlay
            ? ModI18n.Get("hud.toast.on", "Automate Overlay ON")
            : ModI18n.Get("hud.toast.off", "Automate Overlay OFF");
        Game1.addHUDMessage(new HUDMessage(message) { noIcon = true, timeLeft = 1800f });
        Game1.playSound(_showOverlay ? "bigSelect" : "bigDeSelect");
    }

    private void OnWarped(object? sender, GhWarpedEventArgs e)
    {
        if (_showOverlay && Game1.currentLocation != null)
        {
            _currentLocationGroups = MachineGroupScanner.ScanLocation(Game1.currentLocation, _config);
            _cachedLocationKey = Game1.currentLocation.NameOrUniqueName ?? Game1.currentLocation.Name ?? "";
        }
        else
        {
            _currentLocationGroups.Clear();
            _cachedLocationKey = "";
        }
    }

    private void OnReturnedToTitle(object? sender, GhReturnedToTitleEventArgs e)
    {
        _showOverlay = false;
        _elapsedSeconds = 0;
        _currentLocationGroups.Clear();
        _cachedLocationKey = "";
    }

    private void OnRenderedWorld(object? sender, GhRenderedEventArgs e)
    {
        if (!_showOverlay || !IsWorldReady())
            return;

        if (e.SpriteBatch is not SpriteBatch spriteBatch || Game1.staminaRect == null)
            return;

        GameLocation location = Game1.currentLocation;
        string locKey = location.NameOrUniqueName ?? location.Name ?? "";
        if (!string.Equals(_cachedLocationKey, locKey, StringComparison.Ordinal))
        {
            _currentLocationGroups = MachineGroupScanner.ScanLocation(location, _config);
            _cachedLocationKey = locKey;
        }

        int tileSize = Game1.tileSize;
        Color greenFill = new Color(30, 210, 90) * 0.32f;
        Color greenBorder = new Color(40, 255, 110) * 0.85f;
        Color connectorFill = new Color(80, 210, 140) * 0.22f;
        Color redFill = new Color(225, 45, 45) * 0.34f;
        Color redBorder = new Color(255, 70, 70) * 0.88f;
        Color readyDot = new Color(255, 235, 70) * 0.95f;

        for (int g = 0; g < _currentLocationGroups.Count; g++)
        {
            MachineGroup group = _currentLocationGroups[g];
            bool automated = group.IsAutomated;
            Color tileFill = automated ? greenFill : redFill;
            Color borderColor = automated ? greenBorder : redBorder;

            // Draw tile fills.
            foreach (Point tile in group.AllTiles)
            {
                if (!Utility.isOnScreen(tile, tileSize, location))
                    continue;

                Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, new Vector2(tile.X * tileSize, tile.Y * tileSize));
                Rectangle rect = new((int)screenPos.X, (int)screenPos.Y, tileSize, tileSize);

                bool isConnectorOnly = automated && group.ConnectorTiles.Contains(tile);
                spriteBatch.Draw(Game1.staminaRect, rect, isConnectorOnly ? connectorFill : tileFill);

                // Draw clean perimeter borders only on edges outside this connected group.
                const int bw = 3;
                if (!group.AllTiles.Contains(new Point(tile.X, tile.Y - 1)))
                    spriteBatch.Draw(Game1.staminaRect, new Rectangle(rect.X, rect.Y, rect.Width, bw), borderColor);
                if (!group.AllTiles.Contains(new Point(tile.X, tile.Y + 1)))
                    spriteBatch.Draw(Game1.staminaRect, new Rectangle(rect.X, rect.Bottom - bw, rect.Width, bw), borderColor);
                if (!group.AllTiles.Contains(new Point(tile.X - 1, tile.Y)))
                    spriteBatch.Draw(Game1.staminaRect, new Rectangle(rect.X, rect.Y, bw, rect.Height), borderColor);
                if (!group.AllTiles.Contains(new Point(tile.X + 1, tile.Y)))
                    spriteBatch.Draw(Game1.staminaRect, new Rectangle(rect.Right - bw, rect.Y, bw, rect.Height), borderColor);
            }

            // Highlight ready-to-harvest machines inside automated groups with a small gold corner marker.
            if (automated)
            {
                for (int m = 0; m < group.Machines.Count; m++)
                {
                    var (tile, machine) = group.Machines[m];
                    if (!machine.readyForHarvest.Value)
                        continue;

                    Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, new Vector2(tile.X * tileSize, tile.Y * tileSize));
                    spriteBatch.Draw(Game1.staminaRect, new Rectangle((int)screenPos.X + 6, (int)screenPos.Y + 6, 10, 10), readyDot);
                }
            }
        }
    }

    private void OnRenderedHud(object? sender, GhRenderedEventArgs e)
    {
        if (!_showOverlay || !IsWorldReady())
            return;

        if (e.SpriteBatch is not SpriteBatch spriteBatch || Game1.staminaRect == null || Game1.smallFont == null)
            return;

        int activeCount = 0;
        int disconnectedCount = 0;
        for (int i = 0; i < _currentLocationGroups.Count; i++)
        {
            if (_currentLocationGroups[i].IsAutomated)
                activeCount += _currentLocationGroups[i].Machines.Count;
            else
                disconnectedCount += _currentLocationGroups[i].Machines.Count;
        }

        string label = ModI18n.Format("hud.banner", "AUTOMATE OVERLAY  |  Green: {0} linked   Red: {1} unlinked", activeCount, disconnectedCount);
        Vector2 size = Game1.smallFont.MeasureString(label);

        const int padX = 12;
        const int padY = 6;
        Rectangle badge = new(16, 62, (int)size.X + padX * 2, (int)size.Y + padY * 2);

        spriteBatch.Draw(Game1.staminaRect, badge, new Color(20, 28, 24) * 0.85f);
        spriteBatch.Draw(Game1.staminaRect, new Rectangle(badge.X, badge.Y, badge.Width, 2), new Color(70, 230, 120) * 0.9f);
        spriteBatch.Draw(Game1.staminaRect, new Rectangle(badge.X, badge.Bottom - 2, badge.Width, 2), new Color(70, 230, 120) * 0.9f);

        Utility.drawTextWithShadow(
            spriteBatch,
            label,
            Game1.smallFont,
            new Vector2(badge.X + padX, badge.Y + padY),
            Color.White);
    }

    private static bool IsAutomationReady()
    {
        return Game1.hasLoadedGame
               && Game1.player != null
               && Game1.currentLocation != null
               && !Game1.paused;
    }

    private static bool IsWorldReady()
    {
        return Game1.hasLoadedGame
               && Game1.player != null
               && Game1.currentLocation != null
               && !Game1.paused
               && !Game1.eventUp
               && Game1.activeClickableMenu == null;
    }
}
