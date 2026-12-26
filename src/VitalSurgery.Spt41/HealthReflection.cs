using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.NetworkPackets;
using EFT.UI;
using EFT.UI.Health;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41;

/// <summary>
/// Resolves SPT 4.1.x non-generic health and UI targets structurally without patching any
/// generic BaseHealthController&lt;T&gt; or BodyPartHealHelper methods (avoiding Mono shared-generic
/// JIT crashes when OfflineHealthController runs out of raid).
/// </summary>
internal sealed class HealthReflection
{
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public MethodInfo RestoreBodyPartMethod { get; }
    public MethodInfo DoMedEffectMethod { get; }
    public MethodInfo PlayerApplyItemMethod { get; }
    public MethodInfo SwitcherIsInteractiveMethod { get; }
    public MethodInfo UiContextUseItemMethod { get; }
    public MethodInfo HealthBarOnPointerEnterMethod { get; }
    public MethodInfo HealingSelectorTryGetLimbsMethod { get; }
    public MethodInfo PlayerSetQuickSlotItemMethod { get; }
    public MethodInfo MedKitBodyPartPriorityGetter { get; }
    public MethodInfo MedsOperationHaveToContinueMethod { get; }

    public FieldInfo PlayerField { get; }
    public FieldInfo BodyPartRestoredEventField { get; }
    public FieldInfo BaseBodyStateDictField { get; }
    public FieldInfo BaseSkillManagerField { get; }
    public PropertyInfo? BaseSettingsProperty { get; }

    public FieldInfo BodyPartStateIsDestroyedField { get; }
    public FieldInfo BodyPartStateHealthField { get; }

    public PropertyInfo HealthEffectsDamageEffectsProperty { get; }
    public FieldInfo MedKitItemField { get; }
    public FieldInfo SkillSurgeryReducePenaltyField { get; }
    public FieldInfo? SkillSurgerySpeedField { get; }
    public FieldInfo SkillBuffValueField { get; }
    public FieldInfo SpecCostField { get; }

    public MethodInfo NetworkSyncDestroyedBodyPartMethod { get; }
    public MethodInfo NetworkSyncBodyHealthMethod { get; }
    public MethodInfo AddMedEffectMethod { get; }
    public Type MedEffectType { get; }
    public MethodInfo MedEffectInitMethod { get; }
    public Type MedEffectInitActionType { get; }
    public MethodInfo MedEffectInitTrampolineInvokeMethod { get; }

    public FieldInfo SwitcherHealthControllerField { get; }
    public FieldInfo SwitcherItemField { get; }
    public FieldInfo UiContextHealthControllerField { get; }
    public FieldInfo HealthBarHealthControllerField { get; }
    public FieldInfo HealthBarBodyPartField { get; }
    public FieldInfo HealthBarAnimatorField { get; }
    public int HealthBarHighlightedHash { get; }
    public FieldInfo MedsOperationControllerField { get; }
    public FieldInfo MedsOperationBodyPartQueueField { get; }
    public PropertyInfo HandsControllerItemProperty { get; }
    public FieldInfo HandsControllerPlayerField { get; }

    private HealthReflection(
        MethodInfo restoreBodyPartMethod,
        MethodInfo doMedEffectMethod,
        MethodInfo playerApplyItemMethod,
        MethodInfo switcherIsInteractiveMethod,
        MethodInfo uiContextUseItemMethod,
        MethodInfo healthBarOnPointerEnterMethod,
        MethodInfo healingSelectorTryGetLimbsMethod,
        MethodInfo playerSetQuickSlotItemMethod,
        MethodInfo medKitBodyPartPriorityGetter,
        MethodInfo medsOperationHaveToContinueMethod,
        FieldInfo playerField,
        FieldInfo bodyPartRestoredEventField,
        FieldInfo baseBodyStateDictField,
        FieldInfo baseSkillManagerField,
        PropertyInfo? baseSettingsProperty,
        FieldInfo bodyPartStateIsDestroyedField,
        FieldInfo bodyPartStateHealthField,
        PropertyInfo healthEffectsDamageEffectsProperty,
        FieldInfo medKitItemField,
        FieldInfo skillSurgeryReducePenaltyField,
        FieldInfo? skillSurgerySpeedField,
        FieldInfo skillBuffValueField,
        FieldInfo specCostField,
        MethodInfo networkSyncDestroyedBodyPartMethod,
        MethodInfo networkSyncBodyHealthMethod,
        MethodInfo addMedEffectMethod,
        Type medEffectType,
        MethodInfo medEffectInitMethod,
        Type medEffectInitActionType,
        MethodInfo medEffectInitTrampolineInvokeMethod,
        FieldInfo switcherHealthControllerField,
        FieldInfo switcherItemField,
        FieldInfo uiContextHealthControllerField,
        FieldInfo healthBarHealthControllerField,
        FieldInfo healthBarBodyPartField,
        FieldInfo healthBarAnimatorField,
        int healthBarHighlightedHash,
        FieldInfo medsOperationControllerField,
        FieldInfo medsOperationBodyPartQueueField,
        PropertyInfo handsControllerItemProperty,
        FieldInfo handsControllerPlayerField)
    {
        RestoreBodyPartMethod = restoreBodyPartMethod;
        DoMedEffectMethod = doMedEffectMethod;
        PlayerApplyItemMethod = playerApplyItemMethod;
        SwitcherIsInteractiveMethod = switcherIsInteractiveMethod;
        UiContextUseItemMethod = uiContextUseItemMethod;
        HealthBarOnPointerEnterMethod = healthBarOnPointerEnterMethod;
        HealingSelectorTryGetLimbsMethod = healingSelectorTryGetLimbsMethod;
        PlayerSetQuickSlotItemMethod = playerSetQuickSlotItemMethod;
        MedKitBodyPartPriorityGetter = medKitBodyPartPriorityGetter;
        MedsOperationHaveToContinueMethod = medsOperationHaveToContinueMethod;
        PlayerField = playerField;
        BodyPartRestoredEventField = bodyPartRestoredEventField;
        BaseBodyStateDictField = baseBodyStateDictField;
        BaseSkillManagerField = baseSkillManagerField;
        BaseSettingsProperty = baseSettingsProperty;
        BodyPartStateIsDestroyedField = bodyPartStateIsDestroyedField;
        BodyPartStateHealthField = bodyPartStateHealthField;
        HealthEffectsDamageEffectsProperty = healthEffectsDamageEffectsProperty;
        MedKitItemField = medKitItemField;
        SkillSurgeryReducePenaltyField = skillSurgeryReducePenaltyField;
        SkillSurgerySpeedField = skillSurgerySpeedField;
        SkillBuffValueField = skillBuffValueField;
        SpecCostField = specCostField;
        NetworkSyncDestroyedBodyPartMethod = networkSyncDestroyedBodyPartMethod;
        NetworkSyncBodyHealthMethod = networkSyncBodyHealthMethod;
        AddMedEffectMethod = addMedEffectMethod;
        MedEffectType = medEffectType;
        MedEffectInitMethod = medEffectInitMethod;
        MedEffectInitActionType = medEffectInitActionType;
        MedEffectInitTrampolineInvokeMethod = medEffectInitTrampolineInvokeMethod;
        SwitcherHealthControllerField = switcherHealthControllerField;
        SwitcherItemField = switcherItemField;
        UiContextHealthControllerField = uiContextHealthControllerField;
        HealthBarHealthControllerField = healthBarHealthControllerField;
        HealthBarBodyPartField = healthBarBodyPartField;
        HealthBarAnimatorField = healthBarAnimatorField;
        HealthBarHighlightedHash = healthBarHighlightedHash;
        MedsOperationControllerField = medsOperationControllerField;
        MedsOperationBodyPartQueueField = medsOperationBodyPartQueueField;
        HandsControllerItemProperty = handsControllerItemProperty;
        HandsControllerPlayerField = handsControllerPlayerField;
    }

    public static bool TryResolve(ManualLogSource log, out HealthReflection? resolved)
    {
        resolved = null;

        Type ahcType = typeof(ActiveHealthController);
        Type? baseType = ahcType.BaseType;
        if (baseType == null || !baseType.IsGenericType)
        {
            log.LogError("ActiveHealthController does not have the expected generic base health controller type.");
            return false;
        }

        Type[] baseGenericArgs = baseType.GetGenericArguments();

        MethodInfo? restoreBodyPartMethod = AccessTools.Method(
            ahcType,
            nameof(ActiveHealthController.RestoreBodyPart),
            new[] { typeof(EBodyPart), typeof(float) });
        MethodInfo? doMedEffectMethod = AccessTools.Method(
            ahcType,
            nameof(ActiveHealthController.DoMedEffect),
            new[] { typeof(Item), typeof(EBodyPart), typeof(float?) });
        MethodInfo? playerApplyItemMethod = AccessTools.Method(
            typeof(PlayerHealthController),
            nameof(PlayerHealthController.ApplyItem),
            new[] { typeof(Item), typeof(OneAndList<EBodyPart>), typeof(float?) });
        MethodInfo? switcherIsInteractiveMethod = AccessTools.Method(
            typeof(ItemContextInteractionsSwitcher),
            nameof(ItemContextInteractionsSwitcher.IsInteractive),
            new[] { typeof(EItemInfoButton) });
        MethodInfo? uiContextUseItemMethod = AccessTools.Method(
            typeof(ItemUiContext),
            nameof(ItemUiContext.UseItem),
            new[] { typeof(Item) });
        MethodInfo? healthBarOnPointerEnterMethod = AccessTools.Method(
            typeof(HealthBarButton),
            nameof(HealthBarButton.OnPointerEnter),
            new[] { typeof(PointerEventData) });
        MethodInfo? healingSelectorTryGetLimbsMethod = AccessTools.Method(
            typeof(HealingLimbSelector),
            nameof(HealingLimbSelector.TryGetLimbsToHealByItem),
            new[] { typeof(Item), typeof(IHealthController), typeof(List<EBodyPart>).MakeByRefType() });
        MethodInfo? playerSetQuickSlotItemMethod = AccessTools.Method(
            typeof(Player),
            nameof(Player.SetQuickSlotItem),
            new[] { typeof(EBoundItem), typeof(Callback<IHandsController>) });
        MethodInfo? medKitBodyPartPriorityGetter = AccessTools.PropertyGetter(
            typeof(MedKitComponent),
            nameof(MedKitComponent.BodyPartPriority));

        Type medsOperationType = typeof(Player.MedsController.MedsInHandsOperation);
        MethodInfo? medsOperationHaveToContinueMethod = AccessTools.Method(
            medsOperationType,
            nameof(Player.MedsController.MedsInHandsOperation.HaveToContinue),
            Type.EmptyTypes);
        FieldInfo? medsOperationControllerField = AccessTools.Field(medsOperationType, "_controller")
            ?? FindUniqueFieldByType(medsOperationType, typeof(Player.MedsController));
        FieldInfo? medsOperationBodyPartQueueField = AccessTools.Field(medsOperationType, "_bodyPartQueue")
            ?? FindUniqueFieldByType(medsOperationType, typeof(Queue<EBodyPart>));
        PropertyInfo? handsControllerItemProperty = AccessTools.Property(typeof(Player.MedsController), nameof(Player.MedsController.Item));
        FieldInfo? handsControllerPlayerField = AccessTools.Field(typeof(Player.MedsController), "_player");

        Type? openBodyPartStateType = baseType.GetNestedType("BodyPartState", BindingFlags.Public | BindingFlags.NonPublic);
        if (openBodyPartStateType == null)
        {
            log.LogError("Failed to resolve nested BodyPartState type on base health controller.");
            return false;
        }

        Type closedBodyPartStateType = CloseNestedGeneric(openBodyPartStateType, baseGenericArgs);

        FieldInfo? playerField = AccessTools.Field(ahcType, "Player");
        FieldInfo? restoredEventField = AccessTools.Field(ahcType, nameof(ActiveHealthController.BodyPartRestoredEvent));

        Type expectedBodyStateDictType = typeof(Dictionary<,>).MakeGenericType(typeof(EBodyPart), closedBodyPartStateType);
        FieldInfo? baseBodyStateDictField = FindUniqueFieldByType(baseType, expectedBodyStateDictType);
        FieldInfo? baseSkillManagerField = FindUniqueFieldByType(baseType, typeof(SkillManager));
        PropertyInfo? baseSettingsProperty = baseType.GetProperty("_settings", AnyStatic);

        FieldInfo? stateIsDestroyedField = AccessTools.Field(closedBodyPartStateType, "IsDestroyed");
        FieldInfo? stateHealthField = AccessTools.Field(closedBodyPartStateType, "Health");

        PropertyInfo? healthEffectsDamageEffectsProp = AccessTools.Property(
            typeof(HealthEffectsComponent),
            nameof(HealthEffectsComponent.DamageEffects));
        FieldInfo? medKitItemField = AccessTools.Field(typeof(MedKitComponent), "Item");
        if (medKitItemField != null && medKitItemField.FieldType != typeof(Item))
        {
            medKitItemField = null;
        }

        FieldInfo? skillSurgeryReducePenaltyField = AccessTools.Field(
            typeof(SkillManager),
            nameof(SkillManager.SurgeryReducePenalty));
        FieldInfo? skillSurgerySpeedField = AccessTools.Field(
            typeof(SkillManager),
            nameof(SkillManager.SurgerySpeed));
        FieldInfo? skillBuffValueField = skillSurgeryReducePenaltyField != null
            ? AccessTools.Field(skillSurgeryReducePenaltyField.FieldType, "Value")
            : null;
        if (skillBuffValueField != null && skillBuffValueField.FieldType != typeof(float))
        {
            skillBuffValueField = null;
        }

        Type? specType = healthEffectsDamageEffectsProp?.PropertyType.IsGenericType == true
            ? healthEffectsDamageEffectsProp.PropertyType.GetGenericArguments()[1]
            : null;
        FieldInfo? specCostField = specType != null ? AccessTools.Field(specType, "Cost") : null;
        if (specCostField != null && specCostField.FieldType != typeof(int))
        {
            specCostField = null;
        }

        Type? medEffectType = ahcType.GetNestedType("MedEffect", BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo? medEffectInitMethod = medEffectType != null
            ? AccessTools.Method(medEffectType, "Init", new[] { typeof(Item), typeof(float) })
            : null;
        Type? medEffectInitActionType = medEffectType != null
            ? typeof(Action<>).MakeGenericType(medEffectType)
            : null;
        MethodInfo? openTrampolineInvoke = typeof(MedEffectInitTrampoline).GetMethod(
            nameof(MedEffectInitTrampoline.Invoke),
            BindingFlags.Instance | BindingFlags.Public);
        MethodInfo? medEffectInitTrampolineInvokeMethod = openTrampolineInvoke != null && medEffectType != null
            ? openTrampolineInvoke.MakeGenericMethod(medEffectType)
            : null;
        MethodInfo? openAddEffectMethod = ahcType
            .GetMethods(AnyInstance)
            .FirstOrDefault(m =>
                m.Name == "AddEffect" &&
                m.IsGenericMethodDefinition &&
                m.GetGenericArguments().Length == 1 &&
                m.GetParameters().Length == 6 &&
                m.GetParameters()[0].ParameterType == typeof(EBodyPart));
        MethodInfo? addMedEffectMethod = openAddEffectMethod != null && medEffectType != null
            ? openAddEffectMethod.MakeGenericMethod(medEffectType)
            : null;

        FieldInfo? switcherHealthControllerField = AccessTools.Field(typeof(ItemContextInteractionsSwitcher), "_healthController")
            ?? FindUniqueFieldByType(typeof(ItemContextInteractionsSwitcher), typeof(IHealthController));
        FieldInfo? switcherItemField = AccessTools.Field(typeof(ItemContextInteractionsSwitcher), "_item")
            ?? FindUniqueFieldByType(typeof(ItemContextInteractionsSwitcher), typeof(Item));
        FieldInfo? uiContextHealthControllerField = AccessTools.Field(typeof(ItemUiContext), "_healthController")
            ?? FindUniqueFieldByType(typeof(ItemUiContext), typeof(IHealthController));
        FieldInfo? healthBarHealthControllerField = AccessTools.Field(typeof(HealthBarButton), "_healthController")
            ?? FindUniqueFieldByType(typeof(HealthBarButton), typeof(IHealthController));
        FieldInfo? healthBarBodyPartField = AccessTools.Field(typeof(HealthBarButton), "_bodyPart")
            ?? FindUniqueFieldByType(typeof(HealthBarButton), typeof(EBodyPart));
        FieldInfo? healthBarAnimatorField = AccessTools.Field(typeof(HealthBarButton), "_animator")
            ?? FindUniqueFieldByType(typeof(HealthBarButton), typeof(Animator));

        int highlightedHash = Animator.StringToHash("Highlighted");
        FieldInfo? highlightedField = typeof(HealthBarButton).GetField("_highlighted", AnyStatic);
        if (highlightedField != null && highlightedField.GetValue(null) is int resolvedHash)
        {
            highlightedHash = resolvedHash;
        }

        MethodInfo? syncDestroyedMethod = null;
        MethodInfo? syncBodyHealthMethod = null;
        if (restoreBodyPartMethod != null)
        {
            ResolveNetworkSyncMethods(
                ahcType,
                restoreBodyPartMethod,
                out syncDestroyedMethod,
                out syncBodyHealthMethod);
        }

        if (restoreBodyPartMethod == null ||
            doMedEffectMethod == null ||
            playerApplyItemMethod == null ||
            switcherIsInteractiveMethod == null ||
            uiContextUseItemMethod == null ||
            healthBarOnPointerEnterMethod == null ||
            healingSelectorTryGetLimbsMethod == null ||
            playerSetQuickSlotItemMethod == null ||
            medKitBodyPartPriorityGetter == null ||
            medsOperationHaveToContinueMethod == null ||
            medsOperationControllerField == null ||
            medsOperationBodyPartQueueField == null ||
            handsControllerItemProperty == null ||
            handsControllerPlayerField == null ||
            playerField == null ||
            restoredEventField == null ||
            baseBodyStateDictField == null ||
            baseSkillManagerField == null ||
            stateIsDestroyedField == null ||
            stateHealthField == null ||
            healthEffectsDamageEffectsProp == null ||
            medKitItemField == null ||
            skillSurgeryReducePenaltyField == null ||
            skillBuffValueField == null ||
            specCostField == null ||
            syncDestroyedMethod == null ||
            syncBodyHealthMethod == null ||
            addMedEffectMethod == null ||
            medEffectType == null ||
            medEffectInitMethod == null ||
            medEffectInitActionType == null ||
            medEffectInitTrampolineInvokeMethod == null ||
            switcherHealthControllerField == null ||
            switcherItemField == null ||
            uiContextHealthControllerField == null ||
            healthBarHealthControllerField == null ||
            healthBarBodyPartField == null ||
            healthBarAnimatorField == null)
        {
            log.LogError(
                $"VitalSurgery reflection incomplete: " +
                $"Restore={restoreBodyPartMethod != null}, DoMedEffect={doMedEffectMethod != null}, " +
                $"ApplyItem={playerApplyItemMethod != null}, IsInteractive={switcherIsInteractiveMethod != null}, " +
                $"UseItem={uiContextUseItemMethod != null}, OnPointerEnter={healthBarOnPointerEnterMethod != null}, " +
                $"TryGetLimbs={healingSelectorTryGetLimbsMethod != null}, SetQuickSlot={playerSetQuickSlotItemMethod != null}, " +
                $"Priority={medKitBodyPartPriorityGetter != null}, HaveToContinue={medsOperationHaveToContinueMethod != null}, " +
                $"MedsOpFields={medsOperationControllerField != null && medsOperationBodyPartQueueField != null && handsControllerItemProperty != null && handsControllerPlayerField != null}, " +
                $"Player={playerField != null}, " +
                $"RestoredEvent={restoredEventField != null}, BodyStateDict={baseBodyStateDictField != null}, " +
                $"SkillManager={baseSkillManagerField != null}, IsDestroyed={stateIsDestroyedField != null}, " +
                $"Health={stateHealthField != null}, DamageEffects={healthEffectsDamageEffectsProp != null}, " +
                $"MedKitItem={medKitItemField != null}, SurgeryReduce={skillSurgeryReducePenaltyField != null}, " +
                $"SkillBuffValue={skillBuffValueField != null}, SpecCost={specCostField != null}, " +
                $"SyncDestroyed={syncDestroyedMethod != null}, SyncBodyHealth={syncBodyHealthMethod != null}, " +
                $"AddMedEffect={addMedEffectMethod != null}, MedEffectInit={medEffectInitMethod != null}, " +
                $"MedEffectInitTrampoline={medEffectInitActionType != null && medEffectInitTrampolineInvokeMethod != null}, " +
                $"SwitcherFields={switcherHealthControllerField != null && switcherItemField != null}, " +
                $"UiContextHC={uiContextHealthControllerField != null}, " +
                $"HealthBarFields={healthBarHealthControllerField != null && healthBarBodyPartField != null && healthBarAnimatorField != null}.");
            return false;
        }

        resolved = new HealthReflection(
            restoreBodyPartMethod,
            doMedEffectMethod,
            playerApplyItemMethod,
            switcherIsInteractiveMethod,
            uiContextUseItemMethod,
            healthBarOnPointerEnterMethod,
            healingSelectorTryGetLimbsMethod,
            playerSetQuickSlotItemMethod,
            medKitBodyPartPriorityGetter,
            medsOperationHaveToContinueMethod,
            playerField,
            restoredEventField,
            baseBodyStateDictField,
            baseSkillManagerField,
            baseSettingsProperty,
            stateIsDestroyedField,
            stateHealthField,
            healthEffectsDamageEffectsProp,
            medKitItemField,
            skillSurgeryReducePenaltyField,
            skillSurgerySpeedField,
            skillBuffValueField,
            specCostField,
            syncDestroyedMethod,
            syncBodyHealthMethod,
            addMedEffectMethod,
            medEffectType,
            medEffectInitMethod,
            medEffectInitActionType,
            medEffectInitTrampolineInvokeMethod,
            switcherHealthControllerField,
            switcherItemField,
            uiContextHealthControllerField,
            healthBarHealthControllerField,
            healthBarBodyPartField,
            healthBarAnimatorField,
            highlightedHash,
            medsOperationControllerField,
            medsOperationBodyPartQueueField,
            handsControllerItemProperty,
            handsControllerPlayerField);
        return true;
    }

    public bool IsAiController(ActiveHealthController controller)
    {
        return PlayerField.GetValue(controller) is Player player &&
               player.AIData != null &&
               player.AIData.IsAI;
    }

    public float GetSurgeryReducePenalty(ActiveHealthController controller)
    {
        if (BaseSkillManagerField.GetValue(controller) is not SkillManager skills)
        {
            return 0f;
        }

        object? buff = SkillSurgeryReducePenaltyField.GetValue(skills);
        if (buff == null)
        {
            return 0f;
        }

        return SkillBuffValueField.GetValue(buff) is float value ? value : 0f;
    }

    public float GetSurgerySpeedBonus(ActiveHealthController controller)
    {
        if (SkillSurgerySpeedField == null ||
            BaseSkillManagerField.GetValue(controller) is not SkillManager skills)
        {
            return 0f;
        }

        object? buff = SkillSurgerySpeedField.GetValue(skills);
        if (buff == null)
        {
            return 0f;
        }

        return SkillBuffValueField.GetValue(buff) is float value ? value : 0f;
    }

    public Item? GetMedKitItem(MedKitComponent medKit)
    {
        return MedKitItemField.GetValue(medKit) as Item;
    }

    public int GetSpecCost(object damageEffectSpec)
    {
        return (int)SpecCostField.GetValue(damageEffectSpec);
    }

    public bool TryGetDestroyedPartSpec(HealthEffectsComponent healthEffects, out object? spec)
    {
        spec = null;
        if (HealthEffectsDamageEffectsProperty.GetValue(healthEffects) is not IDictionary damageEffects)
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

    public bool TryResolveSurgicalTarget(
        ActiveHealthController controller,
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
            item == null ||
            healthEffects == null)
        {
            return false;
        }

        IHealthController healthView = controller;
        if (requestedPart == EBodyPart.Common)
        {
            int[]? priorityOrdinals = ExtractPriorityOrdinals(medKit);
            bool headDestroyed = healthView.IsBodyPartDestroyed(EBodyPart.Head);
            bool chestDestroyed = healthView.IsBodyPartDestroyed(EBodyPart.Chest);
            bool hasVital = VitalSurgeryPolicy.TrySelectVitalTarget(
                headDestroyed,
                chestDestroyed,
                priorityOrdinals,
                options,
                out VitalBodyPart selectedVital);
            int vitalOrdinal = selectedVital == VitalBodyPart.Head ? (int)EBodyPart.Head : (int)EBodyPart.Chest;

            int[] treatableNonVitals = CollectTreatableNonVitalOrdinals(controller, healthEffects, medKit);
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
                !healthView.IsBodyPartDestroyed(requestedPart))
            {
                return false;
            }

            resolvedPart = requestedPart;
            return true;
        }

        if (VanillaRedirectsCommonToHead(item) &&
            controller.CanApplyToBodyPart(healthEffects, medKit, requestedPart))
        {
            resolvedPart = requestedPart;
            return true;
        }

        return false;
    }

    public bool TryResolveVitalSurgeryTarget(
        ActiveHealthController controller,
        Item? item,
        EBodyPart requestedPart,
        VitalSurgeryOptions options,
        out EBodyPart resolvedPart)
    {
        resolvedPart = default;

        if (!TryValidateSurgicalItem(controller, item, out _, out MedKitComponent? medKit))
        {
            return false;
        }

        IHealthController healthView = controller;
        if (requestedPart == EBodyPart.Common)
        {
            int[]? priorityOrdinals = ExtractPriorityOrdinals(medKit);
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

        if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)requestedPart, out VitalBodyPart vitalPart))
        {
            return false;
        }

        if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options))
        {
            return false;
        }

        if (!healthView.IsBodyPartDestroyed(requestedPart))
        {
            return false;
        }

        resolvedPart = requestedPart;
        return true;
    }

    public int[] GetTreatableNonVitalLimbOrdinals(ActiveHealthController controller, Item? item)
    {
        if (!TryValidateSurgicalItem(
                controller,
                item,
                out HealthEffectsComponent? healthEffects,
                out MedKitComponent? medKit) ||
            healthEffects == null)
        {
            return Array.Empty<int>();
        }

        return CollectTreatableNonVitalOrdinals(controller, healthEffects, medKit);
    }

    private bool TryValidateSurgicalItem(
        ActiveHealthController controller,
        Item? item,
        out HealthEffectsComponent? healthEffects,
        out MedKitComponent? medKit)
    {
        healthEffects = null;
        medKit = null;

        if (item == null ||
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
            specCost: GetSpecCost(spec));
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

    public bool CanApplyVanillaToBodyPart(ActiveHealthController controller, Item? item, EBodyPart bodyPart)
    {
        if (item == null)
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

    public bool VanillaRedirectsCommonToHead(Item? item)
    {
        if (item == null)
        {
            return false;
        }

        // Intentional SPT 4.1 vs SPT 5.0 difference: SPT 4.1's vanilla TryGetBodyPartToApply
        // redirects Common -> Head only when StimulatorBuffs is non-empty, whereas SPT 5.0
        // redirects both Stimulator subclasses and items with non-empty StimulatorBuffs.
        HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
        return healthEffects != null && !string.IsNullOrEmpty(healthEffects.StimulatorBuffs);
    }

    public IHealthEffect? StartVitalMedEffect(ActiveHealthController controller, Meds meds, EBodyPart targetPart)
    {
        float startDelay = ResolveMedEffectStartDelay(meds);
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

        MedEffectInitTrampoline trampoline = new(MedEffectInitMethod, meds);
        Delegate initDelegate = Delegate.CreateDelegate(
            MedEffectInitActionType,
            trampoline,
            MedEffectInitTrampolineInvokeMethod);

        return AddMedEffectMethod.Invoke(
            controller,
            new object?[] { targetPart, (float?)startDelay, (float?)useTime, null, null, initDelegate }) as IHealthEffect;
    }

    private float ResolveMedEffectStartDelay(Item item)
    {
        try
        {
            object? settings = BaseSettingsProperty?.GetValue(null);
            object? effects = settings?.GetType().GetField("Effects", AnyInstance)?.GetValue(settings);
            object? medSettings = effects?.GetType().GetField("MedEffect", AnyInstance)?.GetValue(effects);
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
                FieldInfo? delayField = medSettings.GetType().GetField(fieldName, AnyInstance)
                    ?? medSettings.GetType().GetField("StartDelay", AnyInstance);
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

    private sealed class MedEffectInitTrampoline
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

    private static Type CloseNestedGeneric(Type nestedType, Type[] genericArguments)
    {
        return nestedType.IsGenericTypeDefinition
            ? nestedType.MakeGenericType(genericArguments)
            : nestedType;
    }

    private static FieldInfo? FindUniqueFieldByType(Type ownerType, Type fieldType)
    {
        FieldInfo[] matches = ownerType
            .GetFields(AnyInstance)
            .Where(f => f.FieldType == fieldType)
            .ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static void ResolveNetworkSyncMethods(
        Type ahcType,
        MethodInfo restoreBodyPartMethod,
        out MethodInfo? syncDestroyedMethod,
        out MethodInfo? syncBodyHealthMethod)
    {
        syncDestroyedMethod = AccessTools.Method(
            ahcType,
            "NetworkSyncDestroyedBodyPart",
            new[] { typeof(EBodyPart), typeof(EDamageType) });
        syncBodyHealthMethod = AccessTools.Method(
            ahcType,
            "NetworkSyncBodyHealth",
            new[] { typeof(EBodyPart) });

        if (syncDestroyedMethod != null && syncBodyHealthMethod != null)
        {
            return;
        }

        IEnumerable<KeyValuePair<OpCode, object>>? instructions = PatchProcessor.ReadMethodBody(restoreBodyPartMethod);
        if (instructions == null)
        {
            return;
        }

        foreach (KeyValuePair<OpCode, object> instruction in instructions)
        {
            if (instruction.Key != OpCodes.Call && instruction.Key != OpCodes.Callvirt)
            {
                continue;
            }

            if (instruction.Value is not MethodInfo called || called.DeclaringType != ahcType || called.ReturnType != typeof(void))
            {
                continue;
            }

            ParameterInfo[] parameters = called.GetParameters();
            if (syncDestroyedMethod == null &&
                parameters.Length == 2 &&
                parameters[0].ParameterType == typeof(EBodyPart) &&
                parameters[1].ParameterType == typeof(EDamageType))
            {
                syncDestroyedMethod = called;
            }
            else if (syncBodyHealthMethod == null &&
                     parameters.Length == 1 &&
                     parameters[0].ParameterType == typeof(EBodyPart))
            {
                syncBodyHealthMethod = called;
            }
        }
    }
}
