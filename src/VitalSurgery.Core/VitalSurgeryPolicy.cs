using System;
using System.Collections.Generic;

namespace VitalSurgery.Core;

/// <summary>
/// Pure domain policy shared by SPT 4.1 (Mono) and SPT 5.0 (IL2CPP) plugins.
/// </summary>
public static class VitalSurgeryPolicy
{
    // Matches EFT's EBodyPart enum ordinals.
    public const int InvalidBodyPartOrdinal = -1;
    public const int HeadOrdinal = 0;
    public const int ThoraxOrdinal = 1;
    public const int StomachOrdinal = 2;
    public const int LeftArmOrdinal = 3;
    public const int RightArmOrdinal = 4;
    public const int LeftLegOrdinal = 5;
    public const int RightLegOrdinal = 6;

    // Vanilla EFT MedEffect minor missing-HP (< 10 HP) +20% speed bonus constants.
    private const float MinorMissingHpThreshold = 10f;
    private const float MinorMissingHpSpeedBonus = 0.2f;

    // Matches vanilla CMS/Surv12 non-vital surgical priority: Stomach, RightLeg, LeftLeg, RightArm, LeftArm.
    public static IReadOnlyList<int> DefaultNonVitalLimbOrder { get; } = Array.AsReadOnly(new[]
    {
        StomachOrdinal,
        RightLegOrdinal,
        LeftLegOrdinal,
        RightArmOrdinal,
        LeftArmOrdinal
    });

    public static bool TryMapVitalBodyPart(int bodyPartEnumValue, out VitalBodyPart vitalPart)
    {
        switch (bodyPartEnumValue)
        {
            case HeadOrdinal:
                vitalPart = VitalBodyPart.Head;
                return true;
            case ThoraxOrdinal:
                vitalPart = VitalBodyPart.Thorax;
                return true;
            default:
                vitalPart = default;
                return false;
        }
    }

    public static bool IsVitalSurgeryEnabled(VitalBodyPart vitalPart, VitalSurgeryOptions options)
    {
        return vitalPart switch
        {
            VitalBodyPart.Head => options.AllowHeadSurgery,
            VitalBodyPart.Thorax => options.AllowThoraxSurgery,
            _ => false
        };
    }

    public static float ComputeRestoredMaxHealth(
        float currentMaxHealth,
        float kitHealthRetention,
        float surgerySkillReducePenalty,
        bool applyMaxHpPenalty)
    {
        if (float.IsNaN(currentMaxHealth) || float.IsInfinity(currentMaxHealth) || currentMaxHealth <= 0f)
        {
            return 1f;
        }

        float effectiveRetention;
        if (!applyMaxHpPenalty)
        {
            effectiveRetention = 1f;
        }
        else
        {
            float clampedRetention = ClampUnit(kitHealthRetention);
            float clampedSkillReduction = ClampUnit(surgerySkillReducePenalty);
            effectiveRetention = clampedRetention + (1f - clampedRetention) * clampedSkillReduction;
        }

        float restoredMax = MathF.Ceiling(currentMaxHealth * effectiveRetention);
        return MathF.Max(1f, restoredMax);
    }

    /// <summary>
    /// Computes surgical MedEffect duration matching vanilla EFT formulas:
    /// applies the +20% minor missing-HP (&lt; 10 HP) speed bonus and, when treating a destroyed
    /// part with an item affecting DestroyedPart, divides by (1 + surgerySpeedBonus).
    /// Guards against non-finite inputs and invalid divisors (surgerySpeedBonus &lt;= -1f).
    /// </summary>
    public static float ComputeSurgicalUseTime(
        float baseUseTime,
        float currentHealth,
        float maxHealth,
        bool isBodyPartDestroyed,
        bool affectsDestroyedPart,
        float surgerySpeedBonus)
    {
        if (float.IsNaN(baseUseTime) || float.IsInfinity(baseUseTime) || baseUseTime <= 0f)
        {
            return 0f;
        }

        float speedFactor = 1f;
        if (!float.IsNaN(currentHealth) &&
            !float.IsInfinity(currentHealth) &&
            !float.IsNaN(maxHealth) &&
            !float.IsInfinity(maxHealth) &&
            maxHealth - currentHealth < MinorMissingHpThreshold)
        {
            speedFactor += MinorMissingHpSpeedBonus;
        }

        float useTime = baseUseTime / speedFactor;
        if (isBodyPartDestroyed && affectsDestroyedPart)
        {
            float speedDivisor = 1f + surgerySpeedBonus;
            if (!float.IsNaN(speedDivisor) && !float.IsInfinity(speedDivisor) && speedDivisor > 0f)
            {
                useTime /= speedDivisor;
            }
        }

        return useTime;
    }

    /// <summary>
    /// Checks whether a surgical item can afford restoring a destroyed part given its current
    /// MedKit HP resource, spec cost, and optional resource usage multiplier.
    /// </summary>
    public static bool CanAffordDestroyedPart(
        bool hasDestroyedPartSpec,
        bool hasMedKit,
        float kitResource,
        float specCost,
        float resourceUsageMultiplier = 1f)
    {
        if (!hasDestroyedPartSpec)
        {
            return false;
        }

        if (!hasMedKit)
        {
            return true;
        }

        if (float.IsNaN(kitResource) || float.IsInfinity(kitResource) || kitResource <= 0f)
        {
            return false;
        }

        float effectiveCost = ScaleCost(specCost, resourceUsageMultiplier);
        return kitResource >= effectiveCost;
    }

    /// <summary>
    /// Prepends missing enabled vital parts (in the configured VitalOrder) ahead of a surgical kit's
    /// non-empty BodyPartPriority list without mutating the input array or duplicating entries
    /// already placed by vanilla or other mods. Returns false when the array should stay untouched.
    /// </summary>
    public static bool TryBuildPrioritizedBodyParts(
        int[]? existingPriority,
        VitalSurgeryOptions options,
        out int[] prioritized)
    {
        prioritized = Array.Empty<int>();

        if (!options.PrioritizeVitalsOverLimbs ||
            existingPriority == null ||
            existingPriority.Length == 0)
        {
            return false;
        }

        bool thoraxFirst = options.VitalOrder != VitalSurgeryOrder.HeadFirst;
        int firstOrdinal = thoraxFirst ? ThoraxOrdinal : HeadOrdinal;
        int secondOrdinal = thoraxFirst ? HeadOrdinal : ThoraxOrdinal;

        int firstIndex = Array.IndexOf(existingPriority, firstOrdinal);
        int secondIndex = Array.IndexOf(existingPriority, secondOrdinal);

        bool needFirst = IsVitalOrdinalEnabled(firstOrdinal, options) && firstIndex < 0;
        bool needSecond = IsVitalOrdinalEnabled(secondOrdinal, options) && secondIndex < 0;

        if (!needFirst && !needSecond)
        {
            return false;
        }

        int addedCount = (needFirst ? 1 : 0) + (needSecond ? 1 : 0);
        int[] result = new int[existingPriority.Length + addedCount];

        if (needFirst && needSecond)
        {
            result[0] = firstOrdinal;
            result[1] = secondOrdinal;
            Array.Copy(existingPriority, 0, result, 2, existingPriority.Length);
        }
        else if (needFirst)
        {
            int insertIndex = secondIndex >= 0 ? secondIndex : 0;
            if (insertIndex > 0)
            {
                Array.Copy(existingPriority, 0, result, 0, insertIndex);
            }

            result[insertIndex] = firstOrdinal;
            Array.Copy(existingPriority, insertIndex, result, insertIndex + 1, existingPriority.Length - insertIndex);
        }
        else if (firstIndex >= 0)
        {
            int insertIndex = firstIndex + 1;
            Array.Copy(existingPriority, 0, result, 0, insertIndex);
            result[insertIndex] = secondOrdinal;
            if (insertIndex < existingPriority.Length)
            {
                Array.Copy(existingPriority, insertIndex, result, insertIndex + 1, existingPriority.Length - insertIndex);
            }
        }
        else
        {
            result[0] = secondOrdinal;
            Array.Copy(existingPriority, 0, result, 1, existingPriority.Length);
        }

        prioritized = result;
        return true;
    }

    /// <summary>
    /// Chooses which destroyed vital body part (Head or Thorax) to target when a surgical kit
    /// is triggered without an explicit body part (EBodyPart.Common). Respects per-part toggles,
    /// any explicit Head/Chest ordering in bodyPartPriority, and options.VitalOrder otherwise.
    /// </summary>
    public static bool TrySelectVitalTarget(
        bool headDestroyed,
        bool thoraxDestroyed,
        int[]? bodyPartPriority,
        VitalSurgeryOptions options,
        out VitalBodyPart selectedPart)
    {
        bool canHealHead = headDestroyed && options.AllowHeadSurgery;
        bool canHealThorax = thoraxDestroyed && options.AllowThoraxSurgery;

        if (!canHealHead && !canHealThorax)
        {
            selectedPart = default;
            return false;
        }

        if (canHealHead && canHealThorax)
        {
            if (bodyPartPriority != null && bodyPartPriority.Length > 0)
            {
                int headIndex = Array.IndexOf(bodyPartPriority, HeadOrdinal);
                int thoraxIndex = Array.IndexOf(bodyPartPriority, ThoraxOrdinal);
                if (headIndex >= 0 && (thoraxIndex < 0 || headIndex < thoraxIndex))
                {
                    selectedPart = VitalBodyPart.Head;
                    return true;
                }

                if (thoraxIndex >= 0 && (headIndex < 0 || thoraxIndex < headIndex))
                {
                    selectedPart = VitalBodyPart.Thorax;
                    return true;
                }
            }

            selectedPart = options.VitalOrder == VitalSurgeryOrder.HeadFirst
                ? VitalBodyPart.Head
                : VitalBodyPart.Thorax;
            return true;
        }

        selectedPart = canHealHead ? VitalBodyPart.Head : VitalBodyPart.Thorax;
        return true;
    }

    /// <summary>
    /// Decides whether an unqualified (EBodyPart.Common) use of any surgical item should target
    /// an eligible destroyed vital part ahead of non-vital limbs. Applies consistently across
    /// surgical kits and surgical stimulators.
    /// </summary>
    public static bool ShouldUseVitalTargetOnCommon(
        bool hasTreatableNonVitalLimb,
        VitalSurgeryOptions options)
    {
        return options.PrioritizeVitalsOverLimbs || !hasTreatableNonVitalLimb;
    }

    /// <summary>
    /// Builds the deduplicated body-part ordinal order for the hold-hotbar limb selector wheel,
    /// combining any existing vanilla entries, eligible enabled vital parts (in options.VitalOrder),
    /// and—for surgical stimulators only—treatable non-vital limbs according to
    /// options.PrioritizeVitalsOverLimbs.
    /// </summary>
    public static int[] BuildLimbSelectorOrder(
        IReadOnlyList<int>? existingOrdinals,
        bool canHealHead,
        bool canHealThorax,
        bool isStimulator,
        IReadOnlyList<int>? treatableNonVitalOrdinals,
        VitalSurgeryOptions options)
    {
        bool includeHead = canHealHead && options.AllowHeadSurgery;
        bool includeThorax = canHealThorax && options.AllowThoraxSurgery;

        int existingCount = existingOrdinals?.Count ?? 0;
        int stimLimbCount = isStimulator && treatableNonVitalOrdinals != null
            ? treatableNonVitalOrdinals.Count
            : 0;
        int maxCount = existingCount + stimLimbCount + (includeHead ? 1 : 0) + (includeThorax ? 1 : 0);
        if (maxCount == 0)
        {
            return Array.Empty<int>();
        }

        int[] buffer = new int[maxCount];
        int count = 0;

        void AddUnique(int ordinal)
        {
            if (ordinal == InvalidBodyPartOrdinal)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                if (buffer[i] == ordinal)
                {
                    return;
                }
            }

            buffer[count++] = ordinal;
        }

        void AddVitals()
        {
            if (options.VitalOrder == VitalSurgeryOrder.HeadFirst)
            {
                if (includeHead)
                {
                    AddUnique(HeadOrdinal);
                }

                if (includeThorax)
                {
                    AddUnique(ThoraxOrdinal);
                }
            }
            else
            {
                if (includeThorax)
                {
                    AddUnique(ThoraxOrdinal);
                }

                if (includeHead)
                {
                    AddUnique(HeadOrdinal);
                }
            }
        }

        void AddExisting()
        {
            if (existingOrdinals == null)
            {
                return;
            }

            for (int i = 0; i < existingOrdinals.Count; i++)
            {
                AddUnique(existingOrdinals[i]);
            }
        }

        void AddStimLimbs()
        {
            if (!isStimulator || treatableNonVitalOrdinals == null)
            {
                return;
            }

            for (int i = 0; i < treatableNonVitalOrdinals.Count; i++)
            {
                int ordinal = treatableNonVitalOrdinals[i];
                if (!TryMapVitalBodyPart(ordinal, out _))
                {
                    AddUnique(ordinal);
                }
            }
        }

        if (options.PrioritizeVitalsOverLimbs)
        {
            AddVitals();
            AddExisting();
            AddStimLimbs();
        }
        else
        {
            AddExisting();
            AddStimLimbs();
            AddVitals();
        }

        if (count == 0)
        {
            return Array.Empty<int>();
        }

        if (count == buffer.Length)
        {
            return buffer;
        }

        int[] result = new int[count];
        Array.Copy(buffer, result, count);
        return result;
    }

    /// <summary>
    /// Chooses the highest-priority treatable non-vital limb ordinal (Stomach, legs, arms),
    /// honoring any explicit non-vital BodyPartPriority first and falling back to vanilla
    /// surgical limb order (Stomach, RightLeg, LeftLeg, RightArm, LeftArm).
    /// </summary>
    public static bool TrySelectNonVitalLimbTarget(
        int[]? bodyPartPriority,
        int[]? treatableNonVitalOrdinals,
        out int selectedOrdinal)
    {
        selectedOrdinal = InvalidBodyPartOrdinal;
        if (treatableNonVitalOrdinals == null || treatableNonVitalOrdinals.Length == 0)
        {
            return false;
        }

        if (bodyPartPriority != null && bodyPartPriority.Length > 0)
        {
            for (int i = 0; i < bodyPartPriority.Length; i++)
            {
                int candidate = bodyPartPriority[i];
                if (!TryMapVitalBodyPart(candidate, out _) &&
                    Array.IndexOf(treatableNonVitalOrdinals, candidate) >= 0)
                {
                    selectedOrdinal = candidate;
                    return true;
                }
            }
        }

        for (int i = 0; i < DefaultNonVitalLimbOrder.Count; i++)
        {
            int candidate = DefaultNonVitalLimbOrder[i];
            if (Array.IndexOf(treatableNonVitalOrdinals, candidate) >= 0)
            {
                selectedOrdinal = candidate;
                return true;
            }
        }

        for (int i = 0; i < treatableNonVitalOrdinals.Length; i++)
        {
            int candidate = treatableNonVitalOrdinals[i];
            if (!TryMapVitalBodyPart(candidate, out _))
            {
                selectedOrdinal = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves whether Vital Surgery should override an unqualified (EBodyPart.Common) surgical
    /// item use and which body part ordinal to target. Leaves standard surgical kits (CMS, Surv12)
    /// on vanilla for non-vital limbs while intercepting surgical stimulators whose vanilla
    /// TryGetBodyPartToApply would unconditionally redirect Common to Head.
    /// </summary>
    public static bool TrySelectCommonSurgicalTarget(
        bool hasVitalTarget,
        int vitalTargetOrdinal,
        bool hasNonVitalTarget,
        int nonVitalTargetOrdinal,
        bool vanillaRedirectsCommonToHead,
        VitalSurgeryOptions options,
        out int selectedOrdinal)
    {
        if (ShouldUseVitalTargetOnCommon(hasNonVitalTarget, options) && hasVitalTarget)
        {
            selectedOrdinal = vitalTargetOrdinal;
            return true;
        }

        if (hasNonVitalTarget && vanillaRedirectsCommonToHead)
        {
            selectedOrdinal = nonVitalTargetOrdinal;
            return true;
        }

        selectedOrdinal = InvalidBodyPartOrdinal;
        return false;
    }

    private static bool IsVitalOrdinalEnabled(int ordinal, VitalSurgeryOptions options)
    {
        return ordinal == HeadOrdinal ? options.AllowHeadSurgery : options.AllowThoraxSurgery;
    }

    /// <summary>
    /// Determines whether MedsInHandsOperation.HaveToContinue must be forced false after an effect
    /// completes to prevent multi-use surgical stimulators (or non-HP-healing surgical items whose
    /// queued vital part is already restored with no remaining vanilla effect to treat) from
    /// chain-injecting until resource exhaustion.
    /// </summary>
    public static bool ShouldStopSurgicalContinuation(
        bool hasDestroyedPartSpec,
        bool isStimulator,
        bool healsBodyPartHp,
        bool hasNextBodyPart,
        int nextBodyPartEnumValue,
        bool nextBodyPartIsDestroyed,
        bool nextBodyPartCanApplyVanilla = false)
    {
        if (!hasDestroyedPartSpec)
        {
            return false;
        }

        if (isStimulator)
        {
            return true;
        }

        if (!healsBodyPartHp &&
            hasNextBodyPart &&
            TryMapVitalBodyPart(nextBodyPartEnumValue, out _) &&
            !nextBodyPartIsDestroyed &&
            !nextBodyPartCanApplyVanilla)
        {
            return true;
        }

        return false;
    }

    private static float ClampUnit(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
        {
            return 0f;
        }

        return value >= 1f ? 1f : value;
    }

    private static float ScaleCost(float cost, float resourceUsageMultiplier)
    {
        if (float.IsNaN(cost) || float.IsInfinity(cost) || cost <= 0f)
        {
            return 0f;
        }

        if (float.IsNaN(resourceUsageMultiplier) || float.IsInfinity(resourceUsageMultiplier) || resourceUsageMultiplier <= 0f)
        {
            return 0f;
        }

        return cost * resourceUsageMultiplier;
    }
}
