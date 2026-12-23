using BepInEx.Configuration;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41;

internal sealed class VitalSurgeryConfig
{
    private const string GeneralSection = "General";

    public ConfigEntry<bool> AllowHeadSurgery { get; }
    public ConfigEntry<bool> AllowThoraxSurgery { get; }
    public ConfigEntry<bool> ApplyMaxHpPenalty { get; }

    public VitalSurgeryConfig(ConfigFile config)
    {
        AllowHeadSurgery = config.Bind(
            GeneralSection,
            "Allow Head Surgery",
            true,
            "Allow surgical kits (CMS, Surv12) to restore a blacked-out Head.");

        AllowThoraxSurgery = config.Bind(
            GeneralSection,
            "Allow Thorax Surgery",
            true,
            "Allow surgical kits (CMS, Surv12) to restore a blacked-out Thorax.");

        ApplyMaxHpPenalty = config.Bind(
            GeneralSection,
            "Apply Max HP Penalty",
            true,
            "Apply the surgical kit max-HP reduction (adjusted by Surgery skill) when restoring Head or Thorax. Disable to keep pre-surgery max HP on vital parts; non-vital limbs always use vanilla behavior.");
    }

    public VitalSurgeryOptions ToOptions()
    {
        return new VitalSurgeryOptions(
            AllowHeadSurgery.Value,
            AllowThoraxSurgery.Value,
            ApplyMaxHpPenalty.Value);
    }
}
