using System.Collections.Generic;

namespace GameHub.Stardew.Automate;

/// <summary>
/// Persisted configuration for Automate-gamehub (stored in config.json via IGameHubConfig).
/// </summary>
public sealed class AutomateConfig
{
    /// <summary>
    /// Update ticks between automation cycles (60 ticks = 1 second).
    /// </summary>
    public int AutomationIntervalTicks { get; set; } = 60;

    /// <summary>
    /// Keyboard or gamepad button that toggles the visual machine-group overlay.
    /// </summary>
    public string OverlayKey { get; set; } = "U";

    /// <summary>
    /// Allow paths and flooring tiles to connect chests and machines across gaps.
    /// </summary>
    public bool ConnectViaPaths { get; set; } = true;

    /// <summary>
    /// Run automation across all game locations (including farm buildings and interiors), not only the current location.
    /// </summary>
    public bool EnableInAllLocations { get; set; } = true;

    /// <summary>
    /// Allow Mini-Shipping Bins to act as output-only chests when adjacent to machines.
    /// </summary>
    public bool AutomateShippingBins { get; set; } = false;

    /// <summary>
    /// Allow Junimo Huts to participate as connected chests in machine groups.
    /// </summary>
    public bool ConnectJunimoHuts { get; set; } = true;

    /// <summary>
    /// Only pull items from Casks once they reach Iridium quality.
    /// </summary>
    public bool OnlyHarvestIridiumCasks { get; set; } = true;

    /// <summary>
    /// Optional whitelist of Flooring IDs allowed to act as connectors. When empty, all Flooring/Path tiles connect.
    /// </summary>
    public List<string> ConnectorFloorIds { get; set; } = new();
}
