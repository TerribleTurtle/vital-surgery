using System;
using VitalSurgery.Core;
using Xunit;

namespace VitalSurgery.Core.Tests;

public sealed class VitalSurgeryPolicyTests
{
    [Fact]
    public void OptionsDefault_EnablesHeadThoraxMaxHpPenaltyAndVitalPriority()
    {
        VitalSurgeryOptions defaults = VitalSurgeryOptions.Default;

        Assert.True(defaults.AllowHeadSurgery);
        Assert.True(defaults.AllowThoraxSurgery);
        Assert.True(defaults.ApplyMaxHpPenalty);
        Assert.True(defaults.PrioritizeVitalsOverLimbs);
    }

    [Theory]
    [InlineData(0, true, VitalBodyPart.Head)]
    [InlineData(1, true, VitalBodyPart.Thorax)]
    [InlineData(2, false, VitalBodyPart.Head)] // Stomach
    [InlineData(3, false, VitalBodyPart.Head)] // LeftArm
    [InlineData(4, false, VitalBodyPart.Head)] // RightArm
    [InlineData(5, false, VitalBodyPart.Head)] // LeftLeg
    [InlineData(6, false, VitalBodyPart.Head)] // RightLeg
    [InlineData(7, false, VitalBodyPart.Head)] // Common
    [InlineData(-1, false, VitalBodyPart.Head)]
    public void TryMapVitalBodyPart_MapsOnlyHeadAndThorax(
        int rawEnumValue,
        bool expectedResult,
        VitalBodyPart expectedPart)
    {
        bool mapped = VitalSurgeryPolicy.TryMapVitalBodyPart(rawEnumValue, out VitalBodyPart part);

        Assert.Equal(expectedResult, mapped);
        if (expectedResult)
        {
            Assert.Equal(expectedPart, part);
        }
    }

    [Theory]
    [InlineData(VitalBodyPart.Head, true, false, true)]
    [InlineData(VitalBodyPart.Head, false, true, false)]
    [InlineData(VitalBodyPart.Thorax, true, false, false)]
    [InlineData(VitalBodyPart.Thorax, false, true, true)]
    [InlineData(VitalBodyPart.Head, true, true, true)]
    [InlineData(VitalBodyPart.Thorax, true, true, true)]
    [InlineData(VitalBodyPart.Head, false, false, false)]
    [InlineData(VitalBodyPart.Thorax, false, false, false)]
    [InlineData((VitalBodyPart)99, true, true, false)]
    public void IsVitalSurgeryEnabled_RespectsPerPartTogglesAndInvalidEnums(
        VitalBodyPart part,
        bool allowHead,
        bool allowThorax,
        bool expected)
    {
        var options = new VitalSurgeryOptions(allowHead, allowThorax, applyMaxHpPenalty: true);

        Assert.Equal(expected, VitalSurgeryPolicy.IsVitalSurgeryEnabled(part, options));
    }

    [Theory]
    [InlineData(35f, 0.25f, 0f, true, 9f)]     // Head + CMS min (35 * 0.25 = 8.75 -> 9)
    [InlineData(35f, 0.45f, 0f, true, 16f)]    // Head + CMS max (35 * 0.45 = 15.75 -> 16)
    [InlineData(85f, 0.60f, 0f, true, 52f)]    // Thorax + Surv12 min (IEEE-754 float: 85f * 0.60f = 51.000004f -> Ceil = 52, matching Unity Mathf.Ceil)
    [InlineData(85f, 0.72f, 0f, true, 62f)]    // Thorax + Surv12 max (85 * 0.72 = 61.2 -> 62)
    [InlineData(35f, 0.40f, 0.50f, true, 25f)] // Surgery skill reduces penalty: 0.4 + 0.6*0.5 = 0.7 -> Ceil(24.5) = 25
    [InlineData(35f, 0.40f, -0.5f, true, 14f)] // Negative skill reduction clamps to 0
    [InlineData(35f, 0.40f, 1.50f, true, 35f)] // Skill reduction > 1 clamps to 1
    [InlineData(35f, 0.25f, 0f, false, 35f)]   // Max-HP penalty disabled preserves Head max HP
    [InlineData(85f, 0.25f, 0f, false, 85f)]   // Max-HP penalty disabled preserves Thorax max HP
    [InlineData(1f, 0.25f, 0f, true, 1f)]      // Repeated surgeries never drop below 1 max HP
    [InlineData(0f, 0.50f, 0f, true, 1f)]      // Degenerate zero max HP clamps to 1
    [InlineData(-5f, 0.50f, 0f, true, 1f)]     // Negative max HP clamps to 1
    [InlineData(35f, 0f, 0f, true, 1f)]        // Zero retention clamps to 1
    [InlineData(35f, 1.5f, 0f, true, 35f)]     // Retention > 1 clamps to 1 (no max HP inflation)
    public void ComputeRestoredMaxHealth_MatchesVanillaMathAndClampsSafely(
        float currentMax,
        float kitRetention,
        float skillReduction,
        bool applyPenalty,
        float expectedMax)
    {
        float actual = VitalSurgeryPolicy.ComputeRestoredMaxHealth(
            currentMax,
            kitRetention,
            skillReduction,
            applyPenalty);

        Assert.Equal(expectedMax, actual);
    }

    [Fact]
    public void ComputeRestoredMaxHealth_HandlesNaNAndInfinitySafely()
    {
        Assert.Equal(1f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(float.NaN, 0.5f, 0f, true));
        Assert.Equal(1f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(float.PositiveInfinity, 0.5f, 0f, true));
        Assert.Equal(1f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(float.NegativeInfinity, 0.5f, 0f, true));
        Assert.Equal(35f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(35f, float.NaN, 0f, false));
        Assert.Equal(1f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(35f, float.NaN, 0f, true));
        Assert.Equal(18f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(35f, 0.5f, float.NaN, true));
        Assert.Equal(18f, VitalSurgeryPolicy.ComputeRestoredMaxHealth(35f, 0.5f, float.NegativeInfinity, true));
    }

    [Theory]
    [InlineData(false, false, 0f, 0f, 0f, 1f, false)]    // Item cannot fix DestroyedPart
    [InlineData(true, false, 0f, 0f, 0f, 1f, true)]      // Non-medkit surgical item with DestroyedPart spec
    [InlineData(true, true, 3f, 3f, 0f, 1f, true)]       // CMS (3 uses, cost 0)
    [InlineData(true, true, 0f, 0f, 0f, 1f, false)]      // Truly depleted medkit (0 initial resource)
    [InlineData(true, true, 100f, 0f, 0f, 1f, true)]     // Hybrid kit: prior effects spent HP pool, zero-cost DestroyedPart still allowed
    [InlineData(true, true, 100f, 0f, 1f, 1f, false)]    // Hybrid kit: prior effects spent HP pool, non-zero cost unaffordable
    [InlineData(true, true, 10f, 10f, 10f, 1f, true)]    // Exact resource match
    [InlineData(true, true, 10f, 9.9f, 10f, 1f, false)]  // Insufficient remaining resource
    [InlineData(true, true, 10f, 5f, 10f, 0.5f, true)]   // SPT 5.0 multiplier halves cost to 5
    [InlineData(true, true, 10f, 10f, 10f, 1.5f, false)] // SPT 5.0 multiplier raises cost to 15
    [InlineData(true, true, 10f, 5f, -5f, 1f, true)]     // Negative spec cost clamps to 0
    [InlineData(true, true, 10f, 5f, 10f, 0f, true)]     // Zero multiplier clamps cost to 0
    [InlineData(true, true, 10f, 5f, 10f, -1f, true)]    // Negative multiplier clamps cost to 0
    [InlineData(true, true, -1f, 5f, 0f, 1f, false)]     // Negative initial resource rejected
    [InlineData(true, true, 10f, -1f, 0f, 1f, false)]    // Negative remaining resource rejected
    public void CanAffordDestroyedPart_ValidatesSpecResourceAndMultiplier(
        bool hasSpec,
        bool hasMedKit,
        float initialResource,
        float remainingResource,
        float specCost,
        float multiplier,
        bool expected)
    {
        bool actual = VitalSurgeryPolicy.CanAffordDestroyedPart(
            hasSpec,
            hasMedKit,
            initialResource,
            remainingResource,
            specCost,
            multiplier);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void CanAffordDestroyedPart_RejectsNaNAndInfinityResources()
    {
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, float.NaN, 10f, 0f, 1f));
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, float.PositiveInfinity, 10f, 0f, 1f));
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, float.NaN, 0f, 1f));
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, float.PositiveInfinity, 0f, 1f));
        Assert.True(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, 10f, 5f, float.NaN));
        Assert.True(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, 10f, 5f, float.PositiveInfinity));
    }

    [Fact]
    public void ComputeRemainingResource_DeductsExistingEffectCostsWithMultiplier()
    {
        float remaining = VitalSurgeryPolicy.ComputeRemainingResource(
            initialResource: 100f,
            existingEffectCosts: new[] { 20f, 30f },
            resourceUsageMultiplier: 0.5f);

        Assert.Equal(75f, remaining);
    }

    [Fact]
    public void ComputeRemainingResource_ClampsAtZeroWhenExhausted()
    {
        float remaining = VitalSurgeryPolicy.ComputeRemainingResource(
            initialResource: 10f,
            existingEffectCosts: new[] { 15f, 5f },
            resourceUsageMultiplier: 1f);

        Assert.Equal(0f, remaining);
    }

    [Fact]
    public void ComputeRemainingResource_HandlesNullEmptyAndNonFiniteInputs()
    {
        Assert.Equal(50f, VitalSurgeryPolicy.ComputeRemainingResource(50f, null, 1f));
        Assert.Equal(50f, VitalSurgeryPolicy.ComputeRemainingResource(50f, Array.Empty<float>(), 1f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeRemainingResource(0f, new[] { 1f }, 1f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeRemainingResource(-10f, new[] { 1f }, 1f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeRemainingResource(float.NaN, new[] { 1f }, 1f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeRemainingResource(float.PositiveInfinity, new[] { 1f }, 1f));
        Assert.Equal(50f, VitalSurgeryPolicy.ComputeRemainingResource(50f, new[] { -5f, float.NaN, float.PositiveInfinity }, 1f));
        Assert.Equal(50f, VitalSurgeryPolicy.ComputeRemainingResource(50f, new[] { 20f }, 0f));
        Assert.Equal(50f, VitalSurgeryPolicy.ComputeRemainingResource(50f, new[] { 20f }, float.NaN));
    }

    [Fact]
    public void TryBuildPrioritizedBodyParts_PrependsHeadAndThoraxAheadOfVanillaSurgicalLimbs()
    {
        int[] vanillaSurgical = { 2, 6, 5, 4, 3 }; // Stomach, RightLeg, LeftLeg, RightArm, LeftArm

        bool changed = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            vanillaSurgical,
            VitalSurgeryOptions.Default,
            out int[] prioritized);

        Assert.True(changed);
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, prioritized);
        Assert.Equal(new[] { 2, 6, 5, 4, 3 }, vanillaSurgical); // Input array never mutated
    }

    [Theory]
    [InlineData(true, false, new[] { 0, 2, 6, 5, 4, 3 })]
    [InlineData(false, true, new[] { 1, 2, 6, 5, 4, 3 })]
    public void TryBuildPrioritizedBodyParts_RespectsIndividualVitalToggles(
        bool allowHead,
        bool allowThorax,
        int[] expected)
    {
        int[] vanillaSurgical = { 2, 6, 5, 4, 3 };
        var options = new VitalSurgeryOptions(allowHead, allowThorax, applyMaxHpPenalty: true, prioritizeVitalsOverLimbs: true);

        bool changed = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(vanillaSurgical, options, out int[] prioritized);

        Assert.True(changed);
        Assert.Equal(expected, prioritized);
    }

    [Fact]
    public void TryBuildPrioritizedBodyParts_ReturnsFalseWhenDisabledOrEmptyOrNoVitalsEnabled()
    {
        int[] vanillaSurgical = { 2, 6, 5, 4, 3 };

        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            vanillaSurgical,
            new VitalSurgeryOptions(true, true, true, prioritizeVitalsOverLimbs: false),
            out _));

        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            vanillaSurgical,
            new VitalSurgeryOptions(false, false, true, prioritizeVitalsOverLimbs: true),
            out _));

        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            null,
            VitalSurgeryOptions.Default,
            out _));

        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            Array.Empty<int>(),
            VitalSurgeryOptions.Default,
            out _));
    }

    [Fact]
    public void TryBuildPrioritizedBodyParts_PreservesExistingModOrderAndAvoidsDuplicates()
    {
        // Other mod already specified both vitals in custom order -> leave untouched
        int[] customBoth = { 1, 0, 2, 6, 5, 4, 3 };
        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customBoth,
            VitalSurgeryOptions.Default,
            out _));

        // Other mod added only Chest -> prepend missing Head without duplicating Chest
        int[] customChestOnly = { 1, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customChestOnly,
            VitalSurgeryOptions.Default,
            out int[] withHead));
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, withHead);

        // Other mod added only Head -> insert missing Chest right after Head so Head stays ahead
        int[] customHeadOnly = { 0, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customHeadOnly,
            VitalSurgeryOptions.Default,
            out int[] withChest));
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, withChest);
    }

    [Theory]
    [InlineData(new[] { 2, 0, 6 }, new[] { 2, 0, 1, 6 })] // Head at non-zero index -> Chest inserted right after Head
    [InlineData(new[] { 2, 6, 0 }, new[] { 2, 6, 0, 1 })] // Head at trailing boundary -> Chest appended after Head
    [InlineData(new[] { 2, 1, 6 }, new[] { 2, 0, 1, 6 })] // Chest at non-zero index -> Head inserted right before Chest
    public void TryBuildPrioritizedBodyParts_HandlesNonZeroAndTrailingPartialCustomOrders(
        int[] existingCustom,
        int[] expected)
    {
        bool changed = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            existingCustom,
            VitalSurgeryOptions.Default,
            out int[] prioritized);

        Assert.True(changed);
        Assert.Equal(expected, prioritized);
    }

    [Fact]
    public void TrySelectVitalTarget_DefaultsToHeadBeforeThoraxAndRespectsToggles()
    {
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            VitalSurgeryOptions.Default,
            out VitalBodyPart both));
        Assert.Equal(VitalBodyPart.Head, both);

        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: false,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            VitalSurgeryOptions.Default,
            out VitalBodyPart thoraxOnly));
        Assert.Equal(VitalBodyPart.Thorax, thoraxOnly);

        var thoraxOnlyOpt = new VitalSurgeryOptions(allowHeadSurgery: false, allowThoraxSurgery: true, applyMaxHpPenalty: true);
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            thoraxOnlyOpt,
            out VitalBodyPart headDisabled));
        Assert.Equal(VitalBodyPart.Thorax, headDisabled);

        var noneOpt = new VitalSurgeryOptions(allowHeadSurgery: false, allowThoraxSurgery: false, applyMaxHpPenalty: true);
        Assert.False(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            noneOpt,
            out _));

        Assert.False(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: false,
            thoraxDestroyed: false,
            bodyPartPriority: null,
            VitalSurgeryOptions.Default,
            out _));
    }

    [Fact]
    public void TrySelectVitalTarget_RespectsCustomPriorityPlacingThoraxBeforeHead()
    {
        int[] thoraxFirst = { 1, 0, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            thoraxFirst,
            VitalSurgeryOptions.Default,
            out VitalBodyPart chosen));
        Assert.Equal(VitalBodyPart.Thorax, chosen);

        int[] headFirst = { 0, 1, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            headFirst,
            VitalSurgeryOptions.Default,
            out VitalBodyPart chosenHead));
        Assert.Equal(VitalBodyPart.Head, chosenHead);
    }

    [Fact]
    public void TrySelectVitalTarget_HandlesEmptyBodyPartPriorityLikeSurgicalStims()
    {
        int[] emptyPriority = Array.Empty<int>();

        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            emptyPriority,
            VitalSurgeryOptions.Default,
            out VitalBodyPart both));
        Assert.Equal(VitalBodyPart.Head, both);

        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: false,
            thoraxDestroyed: true,
            emptyPriority,
            VitalSurgeryOptions.Default,
            out VitalBodyPart thoraxOnly));
        Assert.Equal(VitalBodyPart.Thorax, thoraxOnly);

        var headDisabled = new VitalSurgeryOptions(allowHeadSurgery: false, allowThoraxSurgery: true, applyMaxHpPenalty: true);
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            emptyPriority,
            headDisabled,
            out VitalBodyPart fallbackThorax));
        Assert.Equal(VitalBodyPart.Thorax, fallbackThorax);
    }

    [Theory]
    [InlineData(true, 1f, 0f, 1f, true)]  // Surgical stim with MaxHpResource = 1 (MedKitComponent present, zero cost)
    [InlineData(false, 0f, 0f, 1f, true)] // Single-use surgical stim with MaxHpResource = 0 (no MedKitComponent)
    [InlineData(true, 2f, 1f, 1f, true)]  // Multi-use surgical stim with explicit cost
    [InlineData(true, 1f, 1f, 1.5f, false)] // Multiplier pushes cost above 1 remaining use
    public void CanAffordDestroyedPart_SupportsSingleAndMultiUseSurgicalStims(
        bool hasMedKit,
        float resource,
        float specCost,
        float multiplier,
        bool expected)
    {
        Assert.Equal(
            expected,
            VitalSurgeryPolicy.CanAffordDestroyedPart(
                hasDestroyedPartSpec: true,
                hasMedKit: hasMedKit,
                initialKitResource: resource,
                remainingResource: resource,
                specCost: specCost,
                resourceUsageMultiplier: multiplier));
    }

    [Theory]
    [InlineData(true, true, false, true)]   // Prioritize vitals ON + damaged limb -> vitals first
    [InlineData(true, false, false, true)]  // Prioritize vitals ON + no damaged limb -> vitals
    [InlineData(false, true, false, false)] // Prioritize vitals OFF + damaged limb (CMS/Surv12 or 4.1 buffless stim) -> let vanilla fix limb first
    [InlineData(false, false, false, true)] // Prioritize vitals OFF + no damaged limb -> fall back to vitals
    [InlineData(false, true, true, true)]   // Prioritize vitals OFF + vanilla redirects Common to Head (Stimulator/StimulatorBuffs) -> route to vital instead of wasting charge on healthy Head
    [InlineData(false, false, true, true)]  // Prioritize vitals OFF + no damaged limb + vanilla redirects Common to Head -> route to vital
    public void ShouldUseVitalTargetOnCommon_BalancesPriorityLimbFallbackAndHeadRedirect(
        bool prioritizeVitalsOverLimbs,
        bool hasTreatableNonVitalLimb,
        bool vanillaRedirectsCommonToHead,
        bool expected)
    {
        var options = new VitalSurgeryOptions(
            allowHeadSurgery: true,
            allowThoraxSurgery: true,
            applyMaxHpPenalty: true,
            prioritizeVitalsOverLimbs: prioritizeVitalsOverLimbs);

        Assert.Equal(
            expected,
            VitalSurgeryPolicy.ShouldUseVitalTargetOnCommon(
                hasTreatableNonVitalLimb,
                vanillaRedirectsCommonToHead,
                options));
    }

    [Theory]
    [InlineData(false, true, false, true, 0, false, false, false)]  // Normal stim (no DestroyedPart) -> never interfere
    [InlineData(false, false, true, true, 0, false, false, false)]  // Normal medkit -> never interfere
    [InlineData(true, true, false, true, 0, false, false, true)]    // Multi-use surgical stim on restored Head -> stop loop
    [InlineData(true, true, false, true, 1, false, false, true)]    // Multi-use surgical stim on restored Thorax -> stop loop
    [InlineData(true, true, false, true, 5, false, false, true)]    // Multi-use surgical stim on limb -> stop loop (stims never chain-inject)
    [InlineData(true, true, false, false, -1, false, false, true)]  // Multi-use surgical stim even without queue peek -> stop loop
    [InlineData(true, false, false, true, 0, false, false, true)]   // Non-HP-healing surgical item (e.g. StimulatorBuffs/Drugs) with restored Head and no vanilla effect -> stop
    [InlineData(true, false, false, true, 1, false, false, true)]   // Non-HP-healing surgical item with restored Thorax and no vanilla effect -> stop
    [InlineData(true, false, false, true, 0, false, true, false)]   // Non-stim surgical item with active bleed/fracture remaining on Head -> allow continuation
    [InlineData(true, false, false, true, 1, true, false, false)]   // Batch surgery: queued Thorax still destroyed -> allow continuation
    [InlineData(true, false, false, true, 5, false, false, false)]  // Non-vital limb queued on non-stim surgical kit -> leave vanilla
    [InlineData(true, false, false, false, -1, false, false, false)] // Empty queue -> leave vanilla
    [InlineData(true, false, true, true, 1, false, false, false)]   // Hybrid HP-healing surgical kit -> allow continuing HP heal on restored Thorax
    public void ShouldStopSurgicalContinuation_StopsSurgicalStimLoopsWithoutBreakingMedKitsOrBatchSurgery(
        bool hasDestroyedPartSpec,
        bool isStimulator,
        bool healsBodyPartHp,
        bool hasNextBodyPart,
        int nextBodyPartEnumValue,
        bool nextBodyPartIsDestroyed,
        bool nextBodyPartCanApplyVanilla,
        bool expectedStop)
    {
        Assert.Equal(
            expectedStop,
            VitalSurgeryPolicy.ShouldStopSurgicalContinuation(
                hasDestroyedPartSpec,
                isStimulator,
                healsBodyPartHp,
                hasNextBodyPart,
                nextBodyPartEnumValue,
                nextBodyPartIsDestroyed,
                nextBodyPartCanApplyVanilla));
    }
}
