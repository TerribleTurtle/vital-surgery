using System;
using VitalSurgery.Core;
using Xunit;

namespace VitalSurgery.Core.Tests;

public sealed class VitalSurgeryPolicyTests
{
    [Fact]
    public void OptionsDefault_EnablesHeadThoraxAndMaxHpPenalty()
    {
        VitalSurgeryOptions defaults = VitalSurgeryOptions.Default;

        Assert.True(defaults.AllowHeadSurgery);
        Assert.True(defaults.AllowThoraxSurgery);
        Assert.True(defaults.ApplyMaxHpPenalty);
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
}
