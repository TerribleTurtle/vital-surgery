using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41;

/// <summary>
/// Shared Mono health queries and vital-surgery target resolution for SPT 4.1.x without
/// patching any generic BaseHealthController&lt;T&gt; or BodyPartHealHelper methods.
/// </summary>
internal static class HealthContext
{
    public static bool IsAiController(ActiveHealthController? controller)
    {
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (controller == null || bindings == null)
        {
            return false;
        }

        return bindings.Health.PlayerField.GetValue(controller) is Player player &&
               player.AIData != null &&
               player.AIData.IsAI;
    }

    public static float GetSurgeryReducePenalty(ActiveHealthController controller)
    {
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null ||
            bindings.Health.BaseSkillManagerField.GetValue(controller) is not SkillManager skills)
        {
            return 0f;
        }

        object? buff = bindings.Health.SkillSurgeryReducePenaltyField.GetValue(skills);
        if (buff == null)
        {
            return 0f;
        }

        return bindings.Health.SkillBuffValueField.GetValue(buff) is float value ? value : 0f;
    }

    public static float GetSurgerySpeedBonus(ActiveHealthController controller)
    {
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null ||
            bindings.Health.SkillSurgerySpeedField == null ||
            bindings.Health.BaseSkillManagerField.GetValue(controller) is not SkillManager skills)
        {
            return 0f;
        }

        object? buff = bindings.Health.SkillSurgerySpeedField.GetValue(skills);
        if (buff == null)
        {
            return 0f;
        }

        return bindings.Health.SkillBuffValueField.GetValue(buff) is float value ? value : 0f;
    }

    public static Item? GetMedKitItem(MedKitComponent medKit)
    {
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        return bindings?.Health.MedKitItemField.GetValue(medKit) as Item;
    }

    public static bool TryGetDestroyedPartSpec(HealthEffectsComponent healthEffects, out object? spec)
    {
        spec = null;
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null ||
            bindings.Health.HealthEffectsDamageEffectsProperty.GetValue(healthEffects) is not IDictionary damageEffects)
        {
            return false;
        }

        if (!damageEffects.Contains(EDamageEffectType.DestroyedPart))
        {
            return false;
        }

        spec = damageEffects[EDamageEffectType.DestroyedPart];
        return spec != null;
    }

    public static bool TryResolveSurgicalTarget(
        ActiveHealthController? controller,
        Item? item,
        EBodyPart requestedPart,
        VitalSurgeryOptions options,
        out EBodyPart resolvedPart)
    {
        resolvedPart = default;

        if (!TryValidateSurgicalItem(
                controller,
                item,
                out HealthEffectsComponent? healthEffects,
                out MedKitComponent? medKit) ||
            controller == null ||
            item == null ||
            healthEffects == null)
        {
            return false;
        }

        IHealthController healthView = controller;
        if (requestedPart == EBodyPart.Common)
        {
            int[]? priorityOrdinals = ExtractPriorityOrdinals(medKit);
            bool hasVital = TryResolveVitalTargetFromState(
                healthView,
                EBodyPart.Common,
                priorityOrdinals,
                options,
                out EBodyPart selectedVital);

            int[] treatableNonVitals = CollectTreatableNonVitalOrdinals(controller, healthEffects, medKit);
            bool hasNonVital = VitalSurgeryPolicy.TrySelectNonVitalLimbTarget(
                priorityOrdinals,
                treatableNonVitals,
                out int nonVitalOrdinal);

            if (!VitalSurgeryPolicy.TrySelectCommonSurgicalTarget(
                    hasVital,
                    (int)selectedVital,
                    hasNonVital,
                    nonVitalOrdinal,
                    VanillaRedirectsCommonToHead(item),
                    options,
                    out int selectedOrdinal))
            {
                return false;
            }

            resolvedPart = (EBodyPart)selectedOrdinal;
            return true;
        }

        if (VitalSurgeryPolicy.TryMapVitalBodyPart((int)requestedPart, out _))
        {
            return TryResolveVitalTargetFromState(healthView, requestedPart, null, options, out resolvedPart);
        }

        if (VanillaRedirectsCommonToHead(item) &&
            controller.CanApplyToBodyPart(healthEffects, medKit, requestedPart))
        {
            resolvedPart = requestedPart;
            return true;
        }

        return false;
    }

    public static bool TryResolveVitalSurgeryTarget(
        ActiveHealthController? controller,
        Item? item,
        EBodyPart requestedPart,
        VitalSurgeryOptions options,
        out EBodyPart resolvedPart)
    {
        resolvedPart = default;

        if (!TryValidateSurgicalItem(controller, item, out _, out MedKitComponent? medKit) ||
            controller == null)
        {
            return false;
        }

        int[]? priorityOrdinals = requestedPart == EBodyPart.Common
            ? ExtractPriorityOrdinals(medKit)
            : null;
        return TryResolveVitalTargetFromState(controller, requestedPart, priorityOrdinals, options, out resolvedPart);
    }

    public static int[] GetTreatableNonVitalLimbOrdinals(ActiveHealthController? controller, Item? item)
    {
        if (!TryValidateSurgicalItem(
                controller,
                item,
                out HealthEffectsComponent? healthEffects,
                out MedKitComponent? medKit) ||
            controller == null ||
            healthEffects == null)
        {
            return Array.Empty<int>();
        }

        return CollectTreatableNonVitalOrdinals(controller, healthEffects, medKit);
    }

    private static bool TryValidateSurgicalItem(
        ActiveHealthController? controller,
        Item? item,
        out HealthEffectsComponent? healthEffects,
        out MedKitComponent? medKit)
    {
        healthEffects = null;
        medKit = null;

        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null ||
            controller == null ||
            item == null ||
            !((IHealthController)controller).IsAlive ||
            IsAiController(controller) ||
            !controller.ReadyToApplyItem(item).Succeed)
        {
            return false;
        }

        healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        if (healthEffects == null || !TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
        {
            return false;
        }

        medKit = item.GetItemComponent<MedKitComponent>();
        bool hasMedKit = medKit != null;
        float resource = medKit != null ? medKit.HpResource : 0f;
        return VitalSurgeryPolicy.CanAffordDestroyedPart(
            hasDestroyedPartSpec: true,
            hasMedKit: hasMedKit,
            kitResource: resource,
            specCost: GetSpecCost(bindings, spec));
    }

    private static bool TryResolveVitalTargetFromState(
        IHealthController healthView,
        EBodyPart requestedPart,
        int[]? priorityOrdinals,
        VitalSurgeryOptions options,
        out EBodyPart resolvedPart)
    {
        resolvedPart = default;

        if (requestedPart == EBodyPart.Common)
        {
            bool headDestroyed = healthView.IsBodyPartDestroyed(EBodyPart.Head);
            bool chestDestroyed = healthView.IsBodyPartDestroyed(EBodyPart.Chest);
            if (!VitalSurgeryPolicy.TrySelectVitalTarget(
                    headDestroyed,
                    chestDestroyed,
                    priorityOrdinals,
                    options,
                    out VitalBodyPart selected))
            {
                return false;
            }

            resolvedPart = selected == VitalBodyPart.Head ? EBodyPart.Head : EBodyPart.Chest;
            return true;
        }

        if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)requestedPart, out VitalBodyPart vitalPart) ||
            !VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options) ||
            !healthView.IsBodyPartDestroyed(requestedPart))
        {
            return false;
        }

        resolvedPart = requestedPart;
        return true;
    }

    private static int GetSpecCost(HealthBindings bindings, object damageEffectSpec)
    {
        return (int)bindings.Health.SpecCostField.GetValue(damageEffectSpec);
    }

    private static int[]? ExtractPriorityOrdinals(MedKitComponent? medKit)
    {
        EBodyPart[]? rawPriority = medKit?.BodyPartPriority;
        if (rawPriority == null || rawPriority.Length == 0)
        {
            return null;
        }

        int[] priorityOrdinals = new int[rawPriority.Length];
        for (int i = 0; i < rawPriority.Length; i++)
        {
            priorityOrdinals[i] = (int)rawPriority[i];
        }

        return priorityOrdinals;
    }

    private static int[] CollectTreatableNonVitalOrdinals(
        ActiveHealthController controller,
        HealthEffectsComponent healthEffects,
        MedKitComponent? medKit)
    {
        IReadOnlyList<int> defaultOrder = VitalSurgeryPolicy.DefaultNonVitalLimbOrder;
        int count = 0;
        int[] buffer = new int[defaultOrder.Count];
        for (int i = 0; i < defaultOrder.Count; i++)
        {
            int ordinal = defaultOrder[i];
            if (controller.CanApplyToBodyPart(healthEffects, medKit, (EBodyPart)ordinal))
            {
                buffer[count++] = ordinal;
            }
        }

        if (count == 0)
        {
            return Array.Empty<int>();
        }

        if (count == buffer.Length)
        {
            return buffer;
        }

        int[] trimmed = new int[count];
        Array.Copy(buffer, trimmed, count);
        return trimmed;
    }

    public static bool CanApplyVanillaToBodyPart(ActiveHealthController? controller, Item? item, EBodyPart bodyPart)
    {
        if (controller == null || item == null)
        {
            return false;
        }

        HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        if (healthEffects == null)
        {
            return false;
        }

        MedKitComponent? medKit = item.GetItemComponent<MedKitComponent>();
        return controller.CanApplyToBodyPart(healthEffects, medKit, bodyPart);
    }

    public static bool VanillaRedirectsCommonToHead(Item? item)
    {
        if (item == null)
        {
            return false;
        }

        // Match SPT 5.0 for all surgical Stimulator subclasses (even when StimulatorBuffs is
        // empty) so multi-limb Common tie-breaks use DefaultNonVitalLimbOrder (Stomach -> Legs
        // -> Arms) instead of vanilla enum ordinal order (LeftArm before RightLeg). Full-health
        // blocks stay untouched because TrySelectCommonSurgicalTarget returns false when no
        // vital or non-vital part is treatable, and explicit-part calls check CanApplyToBodyPart.
        if (item is Stimulator)
        {
            return true;
        }

        HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        return healthEffects != null && !string.IsNullOrEmpty(healthEffects.StimulatorBuffs);
    }

    public static IHealthEffect? StartVitalMedEffect(ActiveHealthController controller, Meds meds, EBodyPart targetPart)
    {
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null)
        {
            return null;
        }

        float startDelay = ResolveMedEffectStartDelay(bindings, meds);
        IHealthController healthView = controller;
        ValueStruct partHealth = healthView.GetBodyPartHealth(targetPart, rounded: false);
        bool isDestroyed = healthView.IsBodyPartDestroyed(targetPart);
        bool affectsDestroyed = meds.HealthEffectsComponent.AffectsAny(EDamageEffectType.DestroyedPart);
        float surgerySpeedBonus = isDestroyed && affectsDestroyed ? GetSurgerySpeedBonus(controller) : 0f;
        float useTime = VitalSurgeryPolicy.ComputeSurgicalUseTime(
            meds.HealthEffectsComponent.UseTimeFor(targetPart),
            partHealth.Current,
            partHealth.Maximum,
            isDestroyed,
            affectsDestroyed,
            surgerySpeedBonus);

        MedEffectInitTrampoline trampoline = new(bindings.MedEffect.MedEffectInitMethod, meds);
        Delegate initDelegate = Delegate.CreateDelegate(
            bindings.MedEffect.MedEffectInitActionType,
            trampoline,
            bindings.MedEffect.MedEffectInitTrampolineInvokeMethod);

        return bindings.MedEffect.AddMedEffectMethod.Invoke(
            controller,
            new object?[] { targetPart, (float?)startDelay, (float?)useTime, null, null, initDelegate }) as IHealthEffect;
    }

    private static float ResolveMedEffectStartDelay(HealthBindings bindings, Item item)
    {
        try
        {
            object? settings = bindings.Health.BaseSettingsProperty?.GetValue(null);
            object? effects = settings?.GetType().GetField("Effects", HealthBindings.AnyInstance)?.GetValue(settings);
            object? medSettings = effects?.GetType().GetField("MedEffect", HealthBindings.AnyInstance)?.GetValue(effects);
            if (medSettings != null)
            {
                string fieldName = item is Drugs
                    ? "DrugsStartDelay"
                    : item is MedKit
                        ? "MedKitStartDelay"
                        : item is Medical
                            ? "MedicalStartDelay"
                            : item is Stimulator
                                ? "StimulatorStartDelay"
                                : "StartDelay";
                FieldInfo? delayField = medSettings.GetType().GetField(fieldName, HealthBindings.AnyInstance)
                    ?? medSettings.GetType().GetField("StartDelay", HealthBindings.AnyInstance);
                if (delayField?.GetValue(medSettings) is float delay)
                {
                    return delay;
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogWarning($"ResolveMedEffectStartDelay fell back to 0f: {ex.Message}");
        }

        return 0f;
    }

    internal sealed class MedEffectInitTrampoline
    {
        private readonly MethodInfo _initMethod;
        private readonly Item _meds;

        public MedEffectInitTrampoline(MethodInfo initMethod, Item meds)
        {
            _initMethod = initMethod;
            _meds = meds;
        }

        public void Invoke<T>(T effect)
        {
            _initMethod.Invoke(effect, new object[] { _meds, 1f });
        }
    }
}
