using System;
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

namespace VitalSurgery.Spt41;

/// <summary>
/// Resolves SPT 4.1.x non-generic health and UI reflection targets structurally without patching
/// any generic BaseHealthController&lt;T&gt; or BodyPartHealHelper methods (avoiding Mono shared-generic
/// JIT crashes when OfflineHealthController runs out of raid).
/// </summary>
internal sealed class HealthBindings
{
    internal const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public PatchTargets Patches { get; }
    public HealthMembers Health { get; }
    public MedEffectMembers MedEffect { get; }
    public UiMembers Ui { get; }

    private HealthBindings(
        PatchTargets patches,
        HealthMembers health,
        MedEffectMembers medEffect,
        UiMembers ui)
    {
        Patches = patches;
        Health = health;
        MedEffect = medEffect;
        Ui = ui;
    }

    public static bool TryResolve(ManualLogSource log, out HealthBindings? resolved)
    {
        resolved = null;

        Type ahcType = typeof(ActiveHealthController);
        Type? baseType = ahcType.BaseType;
        if (baseType == null || !baseType.IsGenericType)
        {
            log.LogError("ActiveHealthController does not have the expected generic base health controller type.");
            return false;
        }

        if (!TryResolvePatchTargets(log, ahcType, out PatchTargets? patches) || patches == null ||
            !TryResolveHealthMembers(log, ahcType, baseType, patches.RestoreBodyPartMethod, out HealthMembers? health) || health == null ||
            !TryResolveMedEffectMembers(log, ahcType, out MedEffectMembers? medEffect) || medEffect == null ||
            !TryResolveUiMembers(log, out UiMembers? ui) || ui == null)
        {
            return false;
        }

        resolved = new HealthBindings(patches, health, medEffect, ui);
        return true;
    }

    private static bool TryResolvePatchTargets(ManualLogSource log, Type ahcType, out PatchTargets? resolved)
    {
        resolved = null;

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
        MethodInfo? medsOperationHaveToContinueMethod = AccessTools.Method(
            typeof(Player.MedsController.MedsInHandsOperation),
            nameof(Player.MedsController.MedsInHandsOperation.HaveToContinue),
            Type.EmptyTypes);

        if (restoreBodyPartMethod == null ||
            doMedEffectMethod == null ||
            playerApplyItemMethod == null ||
            switcherIsInteractiveMethod == null ||
            uiContextUseItemMethod == null ||
            healthBarOnPointerEnterMethod == null ||
            healingSelectorTryGetLimbsMethod == null ||
            playerSetQuickSlotItemMethod == null ||
            medKitBodyPartPriorityGetter == null ||
            medsOperationHaveToContinueMethod == null)
        {
            log.LogError(
                $"VitalSurgery patch target reflection incomplete: " +
                $"Restore={restoreBodyPartMethod != null}, DoMedEffect={doMedEffectMethod != null}, " +
                $"ApplyItem={playerApplyItemMethod != null}, IsInteractive={switcherIsInteractiveMethod != null}, " +
                $"UseItem={uiContextUseItemMethod != null}, OnPointerEnter={healthBarOnPointerEnterMethod != null}, " +
                $"TryGetLimbs={healingSelectorTryGetLimbsMethod != null}, SetQuickSlot={playerSetQuickSlotItemMethod != null}, " +
                $"Priority={medKitBodyPartPriorityGetter != null}, HaveToContinue={medsOperationHaveToContinueMethod != null}.");
            return false;
        }

        resolved = new PatchTargets(
            restoreBodyPartMethod,
            doMedEffectMethod,
            playerApplyItemMethod,
            switcherIsInteractiveMethod,
            uiContextUseItemMethod,
            healthBarOnPointerEnterMethod,
            healingSelectorTryGetLimbsMethod,
            playerSetQuickSlotItemMethod,
            medKitBodyPartPriorityGetter,
            medsOperationHaveToContinueMethod);
        return true;
    }

    private static bool TryResolveHealthMembers(
        ManualLogSource log,
        Type ahcType,
        Type baseType,
        MethodInfo restoreBodyPartMethod,
        out HealthMembers? resolved)
    {
        resolved = null;

        Type? openBodyPartStateType = baseType.GetNestedType("BodyPartState", BindingFlags.Public | BindingFlags.NonPublic);
        if (openBodyPartStateType == null)
        {
            log.LogError("Failed to resolve nested BodyPartState type on base health controller.");
            return false;
        }

        Type closedBodyPartStateType = CloseNestedGeneric(openBodyPartStateType, baseType.GetGenericArguments());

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

        ResolveNetworkSyncMethods(
            ahcType,
            restoreBodyPartMethod,
            out MethodInfo? syncDestroyedMethod,
            out MethodInfo? syncBodyHealthMethod);

        if (playerField == null ||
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
            syncBodyHealthMethod == null)
        {
            log.LogError(
                $"VitalSurgery health member reflection incomplete: " +
                $"Player={playerField != null}, RestoredEvent={restoredEventField != null}, " +
                $"BodyStateDict={baseBodyStateDictField != null}, SkillManager={baseSkillManagerField != null}, " +
                $"IsDestroyed={stateIsDestroyedField != null}, Health={stateHealthField != null}, " +
                $"DamageEffects={healthEffectsDamageEffectsProp != null}, MedKitItem={medKitItemField != null}, " +
                $"SurgeryReduce={skillSurgeryReducePenaltyField != null}, SkillBuffValue={skillBuffValueField != null}, " +
                $"SpecCost={specCostField != null}, SyncDestroyed={syncDestroyedMethod != null}, " +
                $"SyncBodyHealth={syncBodyHealthMethod != null}.");
            return false;
        }

        resolved = new HealthMembers(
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
            syncBodyHealthMethod);
        return true;
    }

    private static bool TryResolveMedEffectMembers(
        ManualLogSource log,
        Type ahcType,
        out MedEffectMembers? resolved)
    {
        resolved = null;

        Type? medEffectType = ahcType.GetNestedType("MedEffect", BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo? medEffectInitMethod = medEffectType != null
            ? AccessTools.Method(medEffectType, "Init", new[] { typeof(Item), typeof(float) })
            : null;
        Type? medEffectInitActionType = medEffectType != null
            ? typeof(Action<>).MakeGenericType(medEffectType)
            : null;
        MethodInfo? openTrampolineInvoke = typeof(HealthContext.MedEffectInitTrampoline).GetMethod(
            nameof(HealthContext.MedEffectInitTrampoline.Invoke),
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

        if (addMedEffectMethod == null ||
            medEffectInitMethod == null ||
            medEffectInitActionType == null ||
            medEffectInitTrampolineInvokeMethod == null)
        {
            log.LogError(
                $"VitalSurgery MedEffect reflection incomplete: " +
                $"AddMedEffect={addMedEffectMethod != null}, MedEffectInit={medEffectInitMethod != null}, " +
                $"MedEffectInitTrampoline={medEffectInitActionType != null && medEffectInitTrampolineInvokeMethod != null}.");
            return false;
        }

        resolved = new MedEffectMembers(
            addMedEffectMethod,
            medEffectInitMethod,
            medEffectInitActionType,
            medEffectInitTrampolineInvokeMethod);
        return true;
    }

    private static bool TryResolveUiMembers(ManualLogSource log, out UiMembers? resolved)
    {
        resolved = null;

        Type medsOperationType = typeof(Player.MedsController.MedsInHandsOperation);
        FieldInfo? medsOperationControllerField = AccessTools.Field(medsOperationType, "_controller")
            ?? FindUniqueFieldByType(medsOperationType, typeof(Player.MedsController));
        FieldInfo? medsOperationBodyPartQueueField = AccessTools.Field(medsOperationType, "_bodyPartQueue")
            ?? FindUniqueFieldByType(medsOperationType, typeof(Queue<EBodyPart>));
        PropertyInfo? handsControllerItemProperty = AccessTools.Property(typeof(Player.MedsController), nameof(Player.MedsController.Item));
        FieldInfo? handsControllerPlayerField = AccessTools.Field(typeof(Player.MedsController), "_player");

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

        if (medsOperationControllerField == null ||
            medsOperationBodyPartQueueField == null ||
            handsControllerItemProperty == null ||
            handsControllerPlayerField == null ||
            switcherHealthControllerField == null ||
            switcherItemField == null ||
            uiContextHealthControllerField == null ||
            healthBarHealthControllerField == null ||
            healthBarBodyPartField == null ||
            healthBarAnimatorField == null)
        {
            log.LogError(
                $"VitalSurgery UI reflection incomplete: " +
                $"MedsOpFields={medsOperationControllerField != null && medsOperationBodyPartQueueField != null && handsControllerItemProperty != null && handsControllerPlayerField != null}, " +
                $"SwitcherFields={switcherHealthControllerField != null && switcherItemField != null}, " +
                $"UiContextHC={uiContextHealthControllerField != null}, " +
                $"HealthBarFields={healthBarHealthControllerField != null && healthBarBodyPartField != null && healthBarAnimatorField != null}.");
            return false;
        }

        resolved = new UiMembers(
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

    internal sealed class PatchTargets
    {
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

        public PatchTargets(
            MethodInfo restoreBodyPartMethod,
            MethodInfo doMedEffectMethod,
            MethodInfo playerApplyItemMethod,
            MethodInfo switcherIsInteractiveMethod,
            MethodInfo uiContextUseItemMethod,
            MethodInfo healthBarOnPointerEnterMethod,
            MethodInfo healingSelectorTryGetLimbsMethod,
            MethodInfo playerSetQuickSlotItemMethod,
            MethodInfo medKitBodyPartPriorityGetter,
            MethodInfo medsOperationHaveToContinueMethod)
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
        }
    }

    internal sealed class HealthMembers
    {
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

        public HealthMembers(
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
            MethodInfo networkSyncBodyHealthMethod)
        {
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
        }
    }

    internal sealed class MedEffectMembers
    {
        public MethodInfo AddMedEffectMethod { get; }
        public MethodInfo MedEffectInitMethod { get; }
        public Type MedEffectInitActionType { get; }
        public MethodInfo MedEffectInitTrampolineInvokeMethod { get; }

        public MedEffectMembers(
            MethodInfo addMedEffectMethod,
            MethodInfo medEffectInitMethod,
            Type medEffectInitActionType,
            MethodInfo medEffectInitTrampolineInvokeMethod)
        {
            AddMedEffectMethod = addMedEffectMethod;
            MedEffectInitMethod = medEffectInitMethod;
            MedEffectInitActionType = medEffectInitActionType;
            MedEffectInitTrampolineInvokeMethod = medEffectInitTrampolineInvokeMethod;
        }
    }

    internal sealed class UiMembers
    {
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

        public UiMembers(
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
    }
}
