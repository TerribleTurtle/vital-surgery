using System;
using System.Collections.Generic;
using VitalSurgery.Core;
using Xunit;

namespace VitalSurgery.Core.Tests;

public sealed class VitalSurgeryPolicyTests
{
    [Fact]
    public void OptionsDefault_EnablesHeadThoraxMaxHpPenaltyVitalPriorityAndThoraxFirstOrder()
    {
        VitalSurgeryOptions defaults = VitalSurgeryOptions.Default;

        Assert.True(defaults.AllowHeadSurgery);
        Assert.True(defaults.AllowThoraxSurgery);
        Assert.True(defaults.ApplyMaxHpPenalty);
        Assert.True(defaults.PrioritizeVitalsOverLimbs);
        Assert.Equal(VitalSurgeryOrder.ThoraxFirst, defaults.VitalOrder);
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
    [InlineData(false, false, 0f, 0f, 1f, false)]    // Item cannot fix DestroyedPart
    [InlineData(true, false, 0f, 0f, 1f, true)]      // Non-medkit surgical item with DestroyedPart spec
    [InlineData(true, true, 3f, 0f, 1f, true)]       // CMS (3 uses, cost 0)
    [InlineData(true, true, 0f, 0f, 1f, false)]      // Truly depleted medkit (0 resource)
    [InlineData(true, true, 0f, 1f, 1f, false)]      // Depleted medkit with non-zero cost unaffordable
    [InlineData(true, true, 10f, 10f, 1f, true)]     // Exact resource match
    [InlineData(true, true, 9.9f, 10f, 1f, false)]   // Insufficient resource
    [InlineData(true, true, 5f, 10f, 0.5f, true)]    // SPT 5.0 multiplier halves cost to 5
    [InlineData(true, true, 10f, 10f, 1.5f, false)]  // SPT 5.0 multiplier raises cost to 15
    [InlineData(true, true, 5f, -5f, 1f, true)]      // Negative spec cost clamps to 0
    [InlineData(true, true, 5f, 10f, 0f, true)]      // Zero multiplier clamps cost to 0
    [InlineData(true, true, 5f, 10f, -1f, true)]     // Negative multiplier clamps cost to 0
    [InlineData(true, true, -1f, 0f, 1f, false)]     // Negative resource rejected
    public void CanAffordDestroyedPart_ValidatesSpecResourceAndMultiplier(
        bool hasSpec,
        bool hasMedKit,
        float kitResource,
        float specCost,
        float multiplier,
        bool expected)
    {
        bool actual = VitalSurgeryPolicy.CanAffordDestroyedPart(
            hasSpec,
            hasMedKit,
            kitResource,
            specCost,
            multiplier);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void CanAffordDestroyedPart_RejectsNaNAndInfinityResources()
    {
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, float.NaN, 0f, 1f));
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, float.PositiveInfinity, 0f, 1f));
        Assert.False(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, float.NegativeInfinity, 0f, 1f));
        Assert.True(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, 5f, float.NaN));
        Assert.True(VitalSurgeryPolicy.CanAffordDestroyedPart(true, true, 10f, 5f, float.PositiveInfinity));
    }

    [Fact]
    public void BodyPartOrdinalsAndDefaultNonVitalLimbOrder_MatchVanillaAndAreImmutable()
    {
        Assert.Equal(-1, VitalSurgeryPolicy.InvalidBodyPartOrdinal);
        Assert.Equal(0, VitalSurgeryPolicy.HeadOrdinal);
        Assert.Equal(1, VitalSurgeryPolicy.ThoraxOrdinal);
        Assert.Equal(2, VitalSurgeryPolicy.StomachOrdinal);
        Assert.Equal(3, VitalSurgeryPolicy.LeftArmOrdinal);
        Assert.Equal(4, VitalSurgeryPolicy.RightArmOrdinal);
        Assert.Equal(5, VitalSurgeryPolicy.LeftLegOrdinal);
        Assert.Equal(6, VitalSurgeryPolicy.RightLegOrdinal);

        Assert.Equal(
            new[]
            {
                VitalSurgeryPolicy.StomachOrdinal,
                VitalSurgeryPolicy.RightLegOrdinal,
                VitalSurgeryPolicy.LeftLegOrdinal,
                VitalSurgeryPolicy.RightArmOrdinal,
                VitalSurgeryPolicy.LeftArmOrdinal
            },
            VitalSurgeryPolicy.DefaultNonVitalLimbOrder);

        Assert.False(VitalSurgeryPolicy.DefaultNonVitalLimbOrder is int[]);
        if (VitalSurgeryPolicy.DefaultNonVitalLimbOrder is IList<int> list)
        {
            Assert.True(list.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => list[0] = 99);
        }
    }

    [Theory]
    [InlineData(16f, 0f, 85f, true, true, 0f, 16f)]                    // Destroyed Thorax (85 missing >= 10), 0 speed bonus
    [InlineData(16f, 0f, 85f, true, true, 0.5f, 16f / 1.5f)]           // Destroyed Thorax with +50% SurgerySpeed
    [InlineData(16f, 0f, 9f, true, true, 0f, 16f / 1.2f)]              // Heavily penalized destroyed Head (9 missing < 10 -> +20% speed)
    [InlineData(16f, 0f, 9f, true, true, 0.5f, (16f / 1.2f) / 1.5f)]   // Minor missing HP (< 10) + SurgerySpeed combined
    [InlineData(16f, 25f, 35f, true, true, 0f, 16f)]                   // Exactly 10 missing HP does NOT get minor bonus
    [InlineData(16f, 25.1f, 35f, true, true, 0f, 16f / 1.2f)]          // 9.9 missing HP (< 10) gets +20% minor bonus
    [InlineData(16f, 0f, 85f, false, true, 0.5f, 16f)]                 // Not destroyed -> SurgerySpeed divisor not applied
    [InlineData(16f, 0f, 85f, true, false, 0.5f, 16f)]                 // Item does not affect DestroyedPart -> SurgerySpeed not applied
    [InlineData(16f, 0f, 85f, true, true, -0.2f, 16f / 0.8f)]          // Mild negative speed modifier (> -1) slows surgery
    [InlineData(16f, 0f, 85f, true, true, -1f, 16f)]                   // -1f speed bonus guarded against divide-by-zero
    [InlineData(16f, 0f, 85f, true, true, -2.5f, 16f)]                 // < -1f speed bonus guarded against negative time
    [InlineData(0f, 0f, 85f, true, true, 0.5f, 0f)]                    // Zero base use time stays 0
    [InlineData(-5f, 0f, 85f, true, true, 0.5f, 0f)]                   // Negative base use time clamps to 0
    public void ComputeSurgicalUseTime_MatchesVanillaFormulaAndClampsInvalidDivisors(
        float baseUseTime,
        float currentHealth,
        float maxHealth,
        bool isBodyPartDestroyed,
        bool affectsDestroyedPart,
        float surgerySpeedBonus,
        float expectedUseTime)
    {
        float actual = VitalSurgeryPolicy.ComputeSurgicalUseTime(
            baseUseTime,
            currentHealth,
            maxHealth,
            isBodyPartDestroyed,
            affectsDestroyedPart,
            surgerySpeedBonus);

        Assert.Equal(expectedUseTime, actual, precision: 5);
    }

    [Fact]
    public void ComputeSurgicalUseTime_HandlesNaNAndInfinityInputsSafely()
    {
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeSurgicalUseTime(float.NaN, 0f, 85f, true, true, 0f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeSurgicalUseTime(float.PositiveInfinity, 0f, 85f, true, true, 0f));
        Assert.Equal(0f, VitalSurgeryPolicy.ComputeSurgicalUseTime(float.NegativeInfinity, 0f, 85f, true, true, 0f));

        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, float.NaN, 85f, true, true, 0f));
        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, 0f, float.NaN, true, true, 0f));
        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, float.PositiveInfinity, 85f, true, true, 0f));
        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, 0f, float.NegativeInfinity, true, true, 0f));

        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, 0f, 85f, true, true, float.NaN));
        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, 0f, 85f, true, true, float.PositiveInfinity));
        Assert.Equal(16f, VitalSurgeryPolicy.ComputeSurgicalUseTime(16f, 0f, 85f, true, true, float.NegativeInfinity));
    }

    [Fact]
    public void BuildLimbSelectorParts_IncludesVitalsAndStimulatorLimbsRegardlessOfPriorityOptions()
    {
        var thoraxFirstPrioritize = new VitalSurgeryOptions(true, true, true, prioritizeVitalsOverLimbs: true, VitalSurgeryOrder.ThoraxFirst);
        var headFirstPrioritize = new VitalSurgeryOptions(true, true, true, prioritizeVitalsOverLimbs: true, VitalSurgeryOrder.HeadFirst);
        var thoraxFirstLimbsFirst = new VitalSurgeryOptions(true, true, true, prioritizeVitalsOverLimbs: false, VitalSurgeryOrder.ThoraxFirst);
        var headFirstLimbsFirst = new VitalSurgeryOptions(true, true, true, prioritizeVitalsOverLimbs: false, VitalSurgeryOrder.HeadFirst);

        // Non-stim surgical kit: preserves existing limbs + adds enabled vitals; ignores stim-only limb list
        // and does not reorder by PrioritizeVitalsOverLimbs or VitalOrder (EFT renders fixed _views order).
        int[] expectedKitParts = { 2, 6, 0, 1 };
        Assert.Equal(
            expectedKitParts,
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: new[] { 2, 6 },
                canHealHead: true,
                canHealThorax: true,
                isStimulator: false,
                treatableNonVitalOrdinals: new[] { 5, 3 },
                options: thoraxFirstPrioritize));

        Assert.Equal(
            expectedKitParts,
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: new[] { 2, 6 },
                canHealHead: true,
                canHealThorax: true,
                isStimulator: false,
                treatableNonVitalOrdinals: new[] { 5, 3 },
                options: headFirstPrioritize));

        Assert.Equal(
            expectedKitParts,
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: new[] { 2, 6 },
                canHealHead: true,
                canHealThorax: true,
                isStimulator: false,
                treatableNonVitalOrdinals: null,
                options: thoraxFirstLimbsFirst));

        // Surgical stimulator: includes enabled vitals + treatable non-vital limbs regardless of priority options
        Assert.Equal(
            new[] { 0, 1, 2, 5 },
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: null,
                canHealHead: true,
                canHealThorax: true,
                isStimulator: true,
                treatableNonVitalOrdinals: new[] { 2, 5 },
                options: thoraxFirstPrioritize));

        Assert.Equal(
            new[] { 3, 0, 1, 2, 5 },
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: new[] { 3 },
                canHealHead: true,
                canHealThorax: true,
                isStimulator: true,
                treatableNonVitalOrdinals: new[] { 2, 5 },
                options: headFirstLimbsFirst));
    }

    [Fact]
    public void BuildLimbSelectorParts_DeduplicatesExistingEntriesRespectsTogglesAndHandlesEmptyInputs()
    {
        var headDisabled = new VitalSurgeryOptions(allowHeadSurgery: false, allowThoraxSurgery: true, applyMaxHpPenalty: true, prioritizeVitalsOverLimbs: true);

        // Deduplicates vitals and limbs already in existing list, ignores invalid ordinals and smuggled vitals in stim list
        Assert.Equal(
            new[] { 2, 1, 5 },
            VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals: new[] { 2, 1, 2, VitalSurgeryPolicy.InvalidBodyPartOrdinal },
                canHealHead: true,
                canHealThorax: true,
                isStimulator: true,
                treatableNonVitalOrdinals: new[] { 0, 2, 5, 5, VitalSurgeryPolicy.InvalidBodyPartOrdinal },
                options: headDisabled));

        // No eligible vitals and no existing or stim limbs -> empty array
        Assert.Empty(VitalSurgeryPolicy.BuildLimbSelectorParts(
            existingOrdinals: null,
            canHealHead: false,
            canHealThorax: false,
            isStimulator: false,
            treatableNonVitalOrdinals: null,
            options: VitalSurgeryOptions.Default));

        Assert.Empty(VitalSurgeryPolicy.BuildLimbSelectorParts(
            existingOrdinals: Array.Empty<int>(),
            canHealHead: false,
            canHealThorax: false,
            isStimulator: true,
            treatableNonVitalOrdinals: Array.Empty<int>(),
            options: VitalSurgeryOptions.Default));
    }

    [Fact]
    public void TryBuildPrioritizedBodyParts_PrependsThoraxThenHeadByDefaultAndHeadThenThoraxWhenConfigured()
    {
        int[] vanillaSurgical = { 2, 6, 5, 4, 3 }; // Stomach, RightLeg, LeftLeg, RightArm, LeftArm

        bool changedDefault = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            vanillaSurgical,
            VitalSurgeryOptions.Default,
            out int[] prioritizedDefault);

        Assert.True(changedDefault);
        Assert.Equal(new[] { 1, 0, 2, 6, 5, 4, 3 }, prioritizedDefault);
        Assert.Equal(new[] { 2, 6, 5, 4, 3 }, vanillaSurgical); // Input array never mutated

        var headFirstOptions = new VitalSurgeryOptions(
            allowHeadSurgery: true,
            allowThoraxSurgery: true,
            applyMaxHpPenalty: true,
            prioritizeVitalsOverLimbs: true,
            vitalOrder: VitalSurgeryOrder.HeadFirst);

        bool changedHeadFirst = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            vanillaSurgical,
            headFirstOptions,
            out int[] prioritizedHeadFirst);

        Assert.True(changedHeadFirst);
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, prioritizedHeadFirst);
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
        int[] customBoth = { 0, 1, 2, 6, 5, 4, 3 };
        Assert.False(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customBoth,
            VitalSurgeryOptions.Default,
            out _));

        // ThoraxFirst (default): Chest already present -> insert missing Head right after Chest
        int[] customChestOnly = { 1, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customChestOnly,
            VitalSurgeryOptions.Default,
            out int[] withHeadAfterChest));
        Assert.Equal(new[] { 1, 0, 2, 6, 5, 4, 3 }, withHeadAfterChest);

        // ThoraxFirst (default): Head already present -> insert missing Chest right before Head
        int[] customHeadOnly = { 0, 2, 6, 5, 4, 3 };
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customHeadOnly,
            VitalSurgeryOptions.Default,
            out int[] withChestBeforeHead));
        Assert.Equal(new[] { 1, 0, 2, 6, 5, 4, 3 }, withChestBeforeHead);

        // HeadFirst: Chest already present -> insert missing Head right before Chest
        var headFirst = new VitalSurgeryOptions(true, true, true, true, VitalSurgeryOrder.HeadFirst);
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customChestOnly,
            headFirst,
            out int[] withHeadBeforeChest));
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, withHeadBeforeChest);

        // HeadFirst: Head already present -> insert missing Chest right after Head
        Assert.True(VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            customHeadOnly,
            headFirst,
            out int[] withChestAfterHead));
        Assert.Equal(new[] { 0, 1, 2, 6, 5, 4, 3 }, withChestAfterHead);
    }

    [Theory]
    [InlineData(VitalSurgeryOrder.ThoraxFirst, new[] { 2, 0, 6 }, new[] { 2, 1, 0, 6 })] // Head at non-zero index -> Chest inserted right before Head
    [InlineData(VitalSurgeryOrder.ThoraxFirst, new[] { 2, 6, 1 }, new[] { 2, 6, 1, 0 })] // Chest at trailing boundary -> Head appended after Chest
    [InlineData(VitalSurgeryOrder.ThoraxFirst, new[] { 2, 1, 6 }, new[] { 2, 1, 0, 6 })] // Chest at non-zero index -> Head inserted right after Chest
    [InlineData(VitalSurgeryOrder.HeadFirst, new[] { 2, 0, 6 }, new[] { 2, 0, 1, 6 })]   // Head at non-zero index -> Chest inserted right after Head
    [InlineData(VitalSurgeryOrder.HeadFirst, new[] { 2, 6, 0 }, new[] { 2, 6, 0, 1 })]   // Head at trailing boundary -> Chest appended after Head
    [InlineData(VitalSurgeryOrder.HeadFirst, new[] { 2, 1, 6 }, new[] { 2, 0, 1, 6 })]   // Chest at non-zero index -> Head inserted right before Chest
    public void TryBuildPrioritizedBodyParts_HandlesNonZeroAndTrailingPartialCustomOrders(
        VitalSurgeryOrder order,
        int[] existingCustom,
        int[] expected)
    {
        var options = new VitalSurgeryOptions(true, true, true, true, order);
        bool changed = VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(
            existingCustom,
            options,
            out int[] prioritized);

        Assert.True(changed);
        Assert.Equal(expected, prioritized);
    }

    [Fact]
    public void TrySelectVitalTarget_DefaultsToThoraxBeforeHeadAndRespectsOrderAndToggles()
    {
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            VitalSurgeryOptions.Default,
            out VitalBodyPart bothDefault));
        Assert.Equal(VitalBodyPart.Thorax, bothDefault);

        var headFirstOpt = new VitalSurgeryOptions(true, true, true, true, VitalSurgeryOrder.HeadFirst);
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            bodyPartPriority: null,
            headFirstOpt,
            out VitalBodyPart bothHeadFirst));
        Assert.Equal(VitalBodyPart.Head, bothHeadFirst);

        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: false,
            bodyPartPriority: null,
            VitalSurgeryOptions.Default,
            out VitalBodyPart headOnly));
        Assert.Equal(VitalBodyPart.Head, headOnly);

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
    public void TrySelectVitalTarget_RespectsCustomPriorityPlacingHeadOrThoraxFirst()
    {
        int[] thoraxFirst = { 1, 0, 2, 6, 5, 4, 3 };
        var headFirstOpt = new VitalSurgeryOptions(true, true, true, true, VitalSurgeryOrder.HeadFirst);
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            thoraxFirst,
            headFirstOpt,
            out VitalBodyPart chosenThorax));
        Assert.Equal(VitalBodyPart.Thorax, chosenThorax);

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
            out VitalBodyPart bothDefault));
        Assert.Equal(VitalBodyPart.Thorax, bothDefault);

        var headFirstOpt = new VitalSurgeryOptions(true, true, true, true, VitalSurgeryOrder.HeadFirst);
        Assert.True(VitalSurgeryPolicy.TrySelectVitalTarget(
            headDestroyed: true,
            thoraxDestroyed: true,
            emptyPriority,
            headFirstOpt,
            out VitalBodyPart bothHeadFirst));
        Assert.Equal(VitalBodyPart.Head, bothHeadFirst);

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
                kitResource: resource,
                specCost: specCost,
                resourceUsageMultiplier: multiplier));
    }

    [Theory]
    [InlineData(true, true, true)]   // Prioritize vitals ON + damaged limb -> vitals first
    [InlineData(true, false, true)]  // Prioritize vitals ON + no damaged limb -> vitals
    [InlineData(false, true, false)] // Prioritize vitals OFF + damaged limb -> limbs first (for all surgical items)
    [InlineData(false, false, true)] // Prioritize vitals OFF + no damaged limb -> fall back to vitals
    public void ShouldUseVitalTargetOnCommon_AppliesConsistentlyAcrossAllSurgicalItems(
        bool prioritizeVitalsOverLimbs,
        bool hasTreatableNonVitalLimb,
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
                options));
    }

    [Theory]
    [InlineData(new[] { 3, 5 }, null, true, 5)]                      // Default fallback prefers legs over arms (Stomach -> legs -> arms)
    [InlineData(new[] { 3, 6 }, new int[0], true, 6)]                // Empty BodyPartPriority (e.g. surgical stim) prefers RightLeg over LeftArm
    [InlineData(new[] { 2, 3, 5 }, null, true, 2)]                   // Default fallback prefers Stomach first
    [InlineData(new[] { 3, 4 }, null, true, 4)]                      // RightArm before LeftArm (matches vanilla CMS priority)
    [InlineData(new[] { 3, 5 }, new[] { 3, 5 }, true, 3)]            // Explicit BodyPartPriority honored
    [InlineData(new[] { 3, 5 }, new[] { 0, 1, 3, 5 }, true, 3)]      // Vitals in BodyPartPriority ignored when choosing non-vital limb
    [InlineData(new[] { 3 }, new[] { 6, 5 }, true, 3)]               // Falls back to treatable limb not listed in BodyPartPriority
    [InlineData(new int[0], new[] { 2, 6, 5, 4, 3 }, false, -1)]     // No treatable limbs -> false
    [InlineData(new[] { 0, 1 }, new[] { 0, 1, 2 }, false, -1)]       // Vital ordinals ignored
    public void TrySelectNonVitalLimbTarget_RespectsPriorityAndVanillaLimbOrder(
        int[] treatableNonVitals,
        int[]? bodyPartPriority,
        bool expectedResult,
        int expectedOrdinal)
    {
        bool actual = VitalSurgeryPolicy.TrySelectNonVitalLimbTarget(
            bodyPartPriority,
            treatableNonVitals,
            out int selected);

        Assert.Equal(expectedResult, actual);
        Assert.Equal(expectedOrdinal, selected);
    }

    [Theory]
    [InlineData(true, true, 1, true, 3, false, true, 1)]   // CMS, ON, Thorax + LeftArm -> Thorax
    [InlineData(true, true, 1, true, 3, true, true, 1)]    // VitalStim, ON, Thorax + LeftArm -> Thorax
    [InlineData(true, false, -1, true, 3, false, false, -1)] // CMS, ON, LeftArm only -> leave vanilla
    [InlineData(true, false, -1, true, 3, true, true, 3)]  // VitalStim, ON, LeftArm only -> LeftArm (avoid vanilla Head redirect)
    [InlineData(false, true, 1, true, 3, false, false, -1)] // CMS, OFF, Thorax + LeftArm -> leave vanilla (limb first)
    [InlineData(false, true, 1, true, 3, true, true, 3)]   // VitalStim, OFF, Thorax + LeftArm -> LeftArm first (avoid vanilla Head redirect)
    [InlineData(false, true, 1, false, -1, false, true, 1)] // CMS, OFF, Thorax only -> Thorax fallback
    [InlineData(false, true, 1, false, -1, true, true, 1)]  // VitalStim, OFF, Thorax only -> Thorax fallback
    [InlineData(true, false, -1, false, -1, true, false, -1)] // VitalStim, full health -> leave vanilla (buffs on Head)
    [InlineData(false, false, -1, false, -1, true, false, -1)] // VitalStim, OFF, full health -> leave vanilla (buffs on Head)
    public void TrySelectCommonSurgicalTarget_EnforcesUnifiedPriorityWithoutHijackingVanillaKits(
        bool prioritizeVitals,
        bool hasVital,
        int vitalOrdinal,
        bool hasNonVital,
        int nonVitalOrdinal,
        bool vanillaRedirectsCommonToHead,
        bool expectedResult,
        int expectedOrdinal)
    {
        var options = new VitalSurgeryOptions(true, true, true, prioritizeVitals);

        bool actual = VitalSurgeryPolicy.TrySelectCommonSurgicalTarget(
            hasVital,
            vitalOrdinal,
            hasNonVital,
            nonVitalOrdinal,
            vanillaRedirectsCommonToHead,
            options,
            out int selected);

        Assert.Equal(expectedResult, actual);
        Assert.Equal(expectedOrdinal, selected);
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
