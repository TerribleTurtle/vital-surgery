using System;
using BepInEx.Configuration;
using VitalSurgery.Core;

namespace VitalSurgery.Shared;

internal sealed class VitalSurgeryConfig
{
    private const string GeneralSection = "General";
    private const string DiagnosticsSection = "Diagnostics & Self-Test";

    public ConfigEntry<bool> AllowHeadSurgery { get; }
    public ConfigEntry<bool> AllowThoraxSurgery { get; }
    public ConfigEntry<bool> ApplyMaxHpPenalty { get; }
    public ConfigEntry<bool> PrioritizeVitalsOverLimbs { get; }
    public ConfigEntry<VitalSurgeryOrder> VitalOrder { get; }
    public ConfigEntry<bool> VerboseDiagnosticLogging { get; }

    public VitalSurgeryConfig(
        ConfigFile config,
        Action<ConfigEntryBase> drawPlayerBleedBlackButtons,
        Action<ConfigEntryBase> drawNearestAiBleedBlackButton)
    {
        AllowHeadSurgery = config.Bind(
            GeneralSection,
            "Allow Head Surgery",
            true,
            new ConfigDescription(
                "Allow surgical kits and surgical stimulators to restore a blacked-out Head.",
                null,
                new ConfigurationManagerAttributes { Order = 40 }));

        AllowThoraxSurgery = config.Bind(
            GeneralSection,
            "Allow Thorax Surgery",
            true,
            new ConfigDescription(
                "Allow surgical kits and surgical stimulators to restore a blacked-out Thorax.",
                null,
                new ConfigurationManagerAttributes { Order = 30 }));

        ApplyMaxHpPenalty = config.Bind(
            GeneralSection,
            "Apply Max HP Penalty",
            true,
            new ConfigDescription(
                "Apply the surgical kit max-HP reduction (adjusted by Surgery skill) when restoring Head or Thorax. Disable to keep pre-surgery max HP on vital parts; non-vital limbs always use vanilla behavior.",
                null,
                new ConfigurationManagerAttributes { Order = 25 }));

        PrioritizeVitalsOverLimbs = config.Bind(
            GeneralSection,
            "Prioritize Vitals Over Limbs",
            true,
            new ConfigDescription(
                "When using any surgical kit or surgical stimulator via quick-slot tap or right-click Use, repair blacked Head/Thorax before Stomach, legs, and arms. Disable to repair blacked limbs first on all surgical items.",
                null,
                new ConfigurationManagerAttributes { Order = 20 }));

        VitalOrder = config.Bind(
            GeneralSection,
            "Vital Surgery Order",
            VitalSurgeryOrder.ThoraxFirst,
            new ConfigDescription(
                "Choose which destroyed vital body part to repair first when both Head and Thorax are blacked out and enabled (ThoraxFirst or HeadFirst).",
                null,
                new ConfigurationManagerAttributes { Order = 10 }));

        VerboseDiagnosticLogging = config.Bind(
            DiagnosticsSection,
            "Verbose Diagnostic Logging",
            false,
            new ConfigDescription(
                "Log vital-surgery decisions and AI-bot skips to BepInEx LogOutput.log. Keep disabled during normal play.",
                null,
                new ConfigurationManagerAttributes
                {
                    IsAdvanced = true,
                    Order = 30
                }));

        config.Bind(
            DiagnosticsSection,
            "Bleed-Black Player Part",
            string.Empty,
            new ConfigDescription(
                "In-raid self-test only: bleed-black player Head, Thorax, or LeftArm via vanilla DestroyBodyPart(..., LightBleeding).",
                null,
                new ConfigurationManagerAttributes
                {
                    IsAdvanced = true,
                    HideDefaultButton = true,
                    Order = 20,
                    CustomDrawer = drawPlayerBleedBlackButtons
                }));

        config.Bind(
            DiagnosticsSection,
            "Bleed-Black Nearest AI Bot",
            string.Empty,
            new ConfigDescription(
                "In-raid self-test only: bleed-black the nearest alive AI bot's Head and Thorax via vanilla DestroyBodyPart(..., LightBleeding) to verify bots stay on the vanilla path.",
                null,
                new ConfigurationManagerAttributes
                {
                    IsAdvanced = true,
                    HideDefaultButton = true,
                    Order = 10,
                    CustomDrawer = drawNearestAiBleedBlackButton
                }));
    }

    public VitalSurgeryOptions ToOptions()
    {
        return new VitalSurgeryOptions(
            AllowHeadSurgery.Value,
            AllowThoraxSurgery.Value,
            ApplyMaxHpPenalty.Value,
            PrioritizeVitalsOverLimbs.Value,
            VitalOrder.Value);
    }
}
