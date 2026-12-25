namespace VitalSurgery.Core;

/// <summary>
/// Immutable snapshot of player-configured Vital Surgery options.
/// </summary>
public readonly struct VitalSurgeryOptions
{
    public bool AllowHeadSurgery { get; }
    public bool AllowThoraxSurgery { get; }
    public bool ApplyMaxHpPenalty { get; }
    public bool PrioritizeVitalsOverLimbs { get; }
    public VitalSurgeryOrder VitalOrder { get; }

    public VitalSurgeryOptions(
        bool allowHeadSurgery,
        bool allowThoraxSurgery,
        bool applyMaxHpPenalty,
        bool prioritizeVitalsOverLimbs = true,
        VitalSurgeryOrder vitalOrder = VitalSurgeryOrder.ThoraxFirst)
    {
        AllowHeadSurgery = allowHeadSurgery;
        AllowThoraxSurgery = allowThoraxSurgery;
        ApplyMaxHpPenalty = applyMaxHpPenalty;
        PrioritizeVitalsOverLimbs = prioritizeVitalsOverLimbs;
        VitalOrder = vitalOrder;
    }

    public static VitalSurgeryOptions Default => new(
        allowHeadSurgery: true,
        allowThoraxSurgery: true,
        applyMaxHpPenalty: true,
        prioritizeVitalsOverLimbs: true,
        vitalOrder: VitalSurgeryOrder.ThoraxFirst);
}
