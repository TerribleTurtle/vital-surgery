using System;
using BepInEx.Configuration;

namespace VitalSurgery.Shared;

/// <summary>
/// Attribute tag inspected via reflection (type name and public fields) by BepInEx ConfigurationManager.
/// </summary>
internal sealed class ConfigurationManagerAttributes
{
    public Action<ConfigEntryBase>? CustomDrawer;
    public bool? HideDefaultButton;
    public bool? IsAdvanced;
    public int? Order;
}
