using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using VitalSurgery.Core;

namespace VitalSurgery.Spt50;

/// <summary>
/// Shared IL2CPP health queries and vital-surgery target resolution for SPT 5.0 without
/// patching any shared-generic BaseHealthController&lt;T&gt; or BodyPartHealHelper methods.
/// </summary>
internal static class HealthContext
{
    public static bool IsAiController(ActiveHealthController? controller)
    {
        if (controller == null || controller.WasCollected)
        {
            return false;
        }

        Player? player = controller.Player;
        if (player == null)
        {
            return false;
        }

        return player.AIData != null && player.AIData.IsAI;
    }

    public static float GetSurgeryReducePenalty(ActiveHealthController controller)
    {
        SkillManager? skills = controller._skills;
        if (skills == null)
        {
            return 0f;
        }

        SkillManager.FloatBuff? buff = skills.SurgeryReducePenalty;
        return buff != null ? buff.Value : 0f;
    }

    public static float GetSurgerySpeedBonus(ActiveHealthController controller)
    {
        SkillManager? skills = controller._skills;
        if (skills == null)
        {
            return 0f;
        }

        SkillManager.FloatBuff? buff = skills.SurgerySpeed;
        return buff != null ? buff.Value : 0f;
    }

    public static bool TryGetDestroyedPartSpec(
        HealthEffectsComponent healthEffects,
        out DamageEffectSpecification? spec)
    {
        spec = null;
        Il2CppSystem.Collections.Generic.Dictionary<EDamageEffectType, DamageEffectSpecification>? damageEffects =
            healthEffects.DamageEffects;
        if (damageEffects == null || !damageEffects.ContainsKey(EDamageEffectType.DestroyedPart))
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
                out MedKitComponent? medKit,
                out float resourceUsageMultiplier) ||
            controller == null ||
            item == null ||
            healthEffects == null)
        {
            return false;
        }

        if (requestedPart == EBodyPart.Common)
        {
            int[]? priorityOrdinals = ExtractPriorityOrdinals(medKit);
            bool headDestroyed = controller.IsBodyPartDestroyed(EBodyPart.Head);
            bool chestDestroyed = controller.IsBodyPartDestroyed(EBodyPart.Chest);
            bool hasVital = VitalSurgeryPolicy.TrySelectVitalTarget(
                headDestroyed,
                chestDestroyed,
                priorityOrdinals,
                options,
                out VitalBodyPart selectedVital);
            int vitalOrdinal = selectedVital == VitalBodyPart.Head ? (int)EBodyPart.Head : (int)EBodyPart.Chest;

            int[] treatableNonVitals = CollectTreatableNonVitalOrdinals(
                controller,
                healthEffects,
                medKit,
                resourceUsageMultiplier);
            bool hasNonVital = VitalSurgeryPolicy.TrySelectNonVitalLimbTarget(
                priorityOrdinals,
                treatableNonVitals,
                out int nonVitalOrdinal);

            if (!VitalSurgeryPolicy.TrySelectCommonSurgicalTarget(
                    hasVital,
                    vitalOrdinal,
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

        if (VitalSurgeryPolicy.TryMapVitalBodyPart((int)requestedPart, out VitalBodyPart vitalPart))
        {
            if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options) ||
                !controller.IsBodyPartDestroyed(requestedPart))
            {
                return false;
            }

            resolvedPart = requestedPart;
            return true;
        }

        if (VanillaRedirectsCommonToHead(item) &&
            controller.CanApplyToBodyPart(healthEffects, medKit, requestedPart, resourceUsageMultiplier))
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

        if (!TryValidateSurgicalItem(controller, item, out _, out MedKitComponent? medKit, out _) ||
            controller == null)
        {
            return false;
        }

        if (requestedPart == EBodyPart.Common)
        {
            int[]? priorityOrdinals = ExtractPriorityOrdinals(medKit);
            bool headDestroyed = controller.IsBodyPartDestroyed(EBodyPart.Head);
            bool chestDestroyed = controller.IsBodyPartDestroyed(EBodyPart.Chest);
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

        if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)requestedPart, out VitalBodyPart vitalPart))
        {
            return false;
        }

        if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options))
        {
            return false;
        }

        if (!controller.IsBodyPartDestroyed(requestedPart))
        {
            return false;
        }

        resolvedPart = requestedPart;
        return true;
    }

    public static int[] GetTreatableNonVitalLimbOrdinals(ActiveHealthController? controller, Item? item)
    {
        if (!TryValidateSurgicalItem(
                controller,
                item,
                out HealthEffectsComponent? healthEffects,
                out MedKitComponent? medKit,
                out float resourceUsageMultiplier) ||
            controller == null ||
            healthEffects == null)
        {
            return Array.Empty<int>();
        }

        return CollectTreatableNonVitalOrdinals(controller, healthEffects, medKit, resourceUsageMultiplier);
    }

    private static bool TryValidateSurgicalItem(
        ActiveHealthController? controller,
        Item? item,
        out HealthEffectsComponent? healthEffects,
        out MedKitComponent? medKit,
        out float resourceUsageMultiplier)
    {
        healthEffects = null;
        medKit = null;
        resourceUsageMultiplier = 1f;

        if (controller == null ||
            controller.WasCollected ||
            item == null ||
            !controller.IsAlive ||
            IsAiController(controller) ||
            !controller.ReadyToApplyItem(item).Succeed)
        {
            return false;
        }

        healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        if (healthEffects == null || !TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) || spec == null)
        {
            return false;
        }

        medKit = item.GetItemComponent<MedKitComponent>();
        bool hasMedKit = medKit != null;
        float resource = medKit != null ? medKit.HpResource : 0f;
        resourceUsageMultiplier = controller.GetItemResourceUsageMultiplier(item);
        return VitalSurgeryPolicy.CanAffordDestroyedPart(
            hasDestroyedPartSpec: true,
            hasMedKit: hasMedKit,
            kitResource: resource,
            specCost: spec.Cost,
            resourceUsageMultiplier: resourceUsageMultiplier);
    }

    private static int[]? ExtractPriorityOrdinals(MedKitComponent? medKit)
    {
        Il2CppStructArray<EBodyPart>? rawPriority = medKit?.BodyPartPriority;
        if (rawPriority == null || rawPriority.Length == 0)
        {
            return null;
        }

        int len = rawPriority.Length;
        int[] priorityOrdinals = new int[len];
        for (int i = 0; i < len; i++)
        {
            priorityOrdinals[i] = (int)rawPriority[i];
        }

        return priorityOrdinals;
    }

    private static int[] CollectTreatableNonVitalOrdinals(
        ActiveHealthController controller,
        HealthEffectsComponent healthEffects,
        MedKitComponent? medKit,
        float resourceUsageMultiplier)
    {
        IReadOnlyList<int> defaultOrder = VitalSurgeryPolicy.DefaultNonVitalLimbOrder;
        int count = 0;
        int[] buffer = new int[defaultOrder.Count];
        for (int i = 0; i < defaultOrder.Count; i++)
        {
            int ordinal = defaultOrder[i];
            if (controller.CanApplyToBodyPart(healthEffects, medKit, (EBodyPart)ordinal, resourceUsageMultiplier))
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
        if (controller == null || controller.WasCollected || item == null)
        {
            return false;
        }

        HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        if (healthEffects == null)
        {
            return false;
        }

        MedKitComponent? medKit = item.GetItemComponent<MedKitComponent>();
        float resourceUsageMultiplier = controller.GetItemResourceUsageMultiplier(item);
        return controller.CanApplyToBodyPart(healthEffects, medKit, bodyPart, resourceUsageMultiplier);
    }

    public static bool VanillaRedirectsCommonToHead(Item? item)
    {
        if (item == null)
        {
            return false;
        }

        // Intentional SPT 5.0 vs SPT 4.1 difference: SPT 5.0's vanilla TryGetBodyPartToApply
        // redirects Common -> Head for both Stimulator subclasses and items with non-empty
        // StimulatorBuffs, whereas SPT 4.1 only redirects when StimulatorBuffs is non-empty.
        if (item.TryCast<Stimulator>() != null)
        {
            return true;
        }

        HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        return healthEffects != null && !string.IsNullOrEmpty(healthEffects.StimulatorBuffs);
    }

    public static IHealthEffect? StartVitalMedEffect(ActiveHealthController controller, Meds meds, EBodyPart targetPart)
    {
        float startDelay = ResolveMedEffectStartDelay(meds);
        ValueStruct partHealth = controller.GetBodyPartHealth(targetPart, rounded: false);
        bool isDestroyed = controller.IsBodyPartDestroyed(targetPart);
        bool affectsDestroyed = meds.HealthEffectsComponent.AffectsAny(EDamageEffectType.DestroyedPart);
        float surgerySpeedBonus = isDestroyed && affectsDestroyed ? GetSurgerySpeedBonus(controller) : 0f;
        float useTime = VitalSurgeryPolicy.ComputeSurgicalUseTime(
            meds.HealthEffectsComponent.UseTimeFor(targetPart),
            partHealth.Current,
            partHealth.Maximum,
            isDestroyed,
            affectsDestroyed,
            surgerySpeedBonus);

        Il2CppSystem.Action<ActiveHealthController.MedEffect>? initAction =
            DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ActiveHealthController.MedEffect>>(
                new Action<ActiveHealthController.MedEffect>(effect => effect.Init(meds, 1f)));
        if (initAction == null)
        {
            return null;
        }

        ActiveHealthController.MedEffect? created = controller.AddEffect<ActiveHealthController.MedEffect>(
            targetPart,
            new Il2CppSystem.Nullable<float>(startDelay),
            new Il2CppSystem.Nullable<float>(useTime),
            new Il2CppSystem.Nullable<float>(),
            new Il2CppSystem.Nullable<float>(),
            initAction);

        return created?.TryCast<IHealthEffect>();
    }

    private static float ResolveMedEffectStartDelay(Item item)
    {
        var medSettings = BaseHealthController<ActiveHealthController.Effect>._settings?.Effects?.MedEffect;
        if (medSettings == null)
        {
            return 0f;
        }

        if (item.TryCast<Drugs>() != null)
        {
            return medSettings.DrugsStartDelay;
        }

        if (item.TryCast<MedKit>() != null)
        {
            return medSettings.MedKitStartDelay;
        }

        if (item.TryCast<Medical>() != null)
        {
            return medSettings.MedicalStartDelay;
        }

        if (item.TryCast<Stimulator>() != null)
        {
            return medSettings.StimulatorStartDelay;
        }

        return medSettings.StartDelay;
    }
}
