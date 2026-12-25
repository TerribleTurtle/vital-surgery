using System;
using System.Collections.Generic;

namespace VitalSurgery.Core;

/// <summary>
/// Pure domain policy shared by SPT 4.1 (Mono) and SPT 5.0 (IL2CPP) plugins.
/// </summary>
public static class VitalSurgeryPolicy
{
    // Matches EFT's EBodyPart enum ordinals (Head = 0, Chest = 1).
    private const int HeadOrdinal = 0;
    private const int ThoraxOrdinal = 1;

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
    /// Checks whether a surgical item can afford restoring a destroyed part, matching vanilla
    /// UpdateCache semantics: non-empty kits with a zero-cost DestroyedPart entry remain usable
    /// even if prior effects consumed the remaining HP pool.
    /// </summary>
    public static bool CanAffordDestroyedPart(
        bool hasDestroyedPartSpec,
        bool hasMedKit,
        float initialKitResource,
        float remainingResource,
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

        if (float.IsNaN(initialKitResource) || float.IsInfinity(initialKitResource) || initialKitResource <= 0f)
        {
            return false;
        }

        if (float.IsNaN(remainingResource) || float.IsInfinity(remainingResource) || remainingResource < 0f)
        {
            return false;
        }

        float effectiveCost = ScaleCost(specCost, resourceUsageMultiplier);
        return remainingResource >= effectiveCost;
    }

    public static float ComputeRemainingResource(
        float initialResource,
        IEnumerable<float>? existingEffectCosts,
        float resourceUsageMultiplier = 1f)
    {
        if (float.IsNaN(initialResource) || float.IsInfinity(initialResource) || initialResource <= 0f)
        {
            return 0f;
        }

        float remaining = initialResource;
        if (existingEffectCosts != null)
        {
            foreach (float cost in existingEffectCosts)
            {
                remaining -= ScaleCost(cost, resourceUsageMultiplier);
                if (remaining <= 0f)
                {
                    return 0f;
                }
            }
        }

        return remaining;
    }

    /// <summary>
    /// Prepends missing enabled vital parts (Head, then Thorax) ahead of a surgical kit's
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

        int headIndex = Array.IndexOf(existingPriority, HeadOrdinal);
        int thoraxIndex = Array.IndexOf(existingPriority, ThoraxOrdinal);

        bool needHead = options.AllowHeadSurgery && headIndex < 0;
        bool needThorax = options.AllowThoraxSurgery && thoraxIndex < 0;

        if (!needHead && !needThorax)
        {
            return false;
        }

        int addedCount = (needHead ? 1 : 0) + (needThorax ? 1 : 0);
        int[] result = new int[existingPriority.Length + addedCount];

        if (needHead && needThorax)
        {
            result[0] = HeadOrdinal;
            result[1] = ThoraxOrdinal;
            Array.Copy(existingPriority, 0, result, 2, existingPriority.Length);
        }
        else if (needHead)
        {
            int insertIndex = thoraxIndex >= 0 ? thoraxIndex : 0;
            if (insertIndex > 0)
            {
                Array.Copy(existingPriority, 0, result, 0, insertIndex);
            }

            result[insertIndex] = HeadOrdinal;
            Array.Copy(existingPriority, insertIndex, result, insertIndex + 1, existingPriority.Length - insertIndex);
        }
        else if (headIndex >= 0)
        {
            int insertIndex = headIndex + 1;
            Array.Copy(existingPriority, 0, result, 0, insertIndex);
            result[insertIndex] = ThoraxOrdinal;
            if (insertIndex < existingPriority.Length)
            {
                Array.Copy(existingPriority, insertIndex, result, insertIndex + 1, existingPriority.Length - insertIndex);
            }
        }
        else
        {
            result[0] = ThoraxOrdinal;
            Array.Copy(existingPriority, 0, result, 1, existingPriority.Length);
        }

        prioritized = result;
        return true;
    }

    /// <summary>
    /// Chooses which destroyed vital body part (Head or Thorax) to target when a surgical kit
    /// is triggered without an explicit body part (EBodyPart.Common). Respects per-part toggles
    /// and any explicit Head/Chest ordering in bodyPartPriority; defaults to Head before Thorax.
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
                if (thoraxIndex >= 0 && (headIndex < 0 || thoraxIndex < headIndex))
                {
                    selectedPart = VitalBodyPart.Thorax;
                    return true;
                }
            }

            selectedPart = VitalBodyPart.Head;
            return true;
        }

        selectedPart = canHealHead ? VitalBodyPart.Head : VitalBodyPart.Thorax;
        return true;
    }

    /// <summary>
    /// Decides whether an unqualified (EBodyPart.Common) use of a surgical item should route to
    /// an eligible destroyed vital part rather than delegating to vanilla non-vital limb handling.
    /// When vanilla TryGetBodyPartToApply unconditionally redirects Common to Head (e.g. Stimulator
    /// in SPT 5.0 or non-empty StimulatorBuffs), delegating to vanilla cannot restore a non-vital
    /// limb and would waste the charge on a healthy Head, so vital routing takes precedence.
    /// </summary>
    public static bool ShouldUseVitalTargetOnCommon(
        bool hasTreatableNonVitalLimb,
        bool vanillaRedirectsCommonToHead,
        VitalSurgeryOptions options)
    {
        return options.PrioritizeVitalsOverLimbs ||
               !hasTreatableNonVitalLimb ||
               vanillaRedirectsCommonToHead;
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
