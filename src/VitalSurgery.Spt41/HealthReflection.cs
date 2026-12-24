using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;

namespace VitalSurgery.Spt41;

/// <summary>
/// Resolves obfuscated SPT 4.1.x health controller types, fields, and methods structurally
/// without hardcoding GClass/unicode identifiers or using Harmony transpilers.
/// </summary>
internal sealed class HealthReflection
{
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly ConditionalWeakTable<object, ActiveHealthController> _helperOwners = new();

    public Type ClosedHelperType { get; }

    public ConstructorInfo ActiveHealthControllerCtor { get; }
    public MethodInfo RestoreBodyPartMethod { get; }
    public MethodInfo CanApplyMethod { get; }
    public MethodInfo UpdateCacheMethod { get; }
    public MethodInfo MedKitBodyPartPriorityGetter { get; }

    public FieldInfo PlayerField { get; }
    public FieldInfo BodyPartRestoredEventField { get; }
    public FieldInfo BaseBodyStateDictField { get; }
    public FieldInfo BaseHealHelperDictField { get; }
    public FieldInfo BaseSkillManagerField { get; }

    public FieldInfo BodyPartStateIsDestroyedField { get; }
    public FieldInfo BodyPartStateHealthField { get; }

    public FieldInfo HelperBodyPartField { get; }
    public FieldInfo HelperBodyStateField { get; }
    public FieldInfo HelperEffectsToHealField { get; }
    public FieldInfo HelperSpecsCacheField { get; }
    public MethodInfo HelperCanBeHealedSetter { get; }

    public PropertyInfo HealthEffectsDamageEffectsProperty { get; }
    public FieldInfo MedKitItemField { get; }
    public FieldInfo SkillSurgeryReducePenaltyField { get; }
    public FieldInfo SkillBuffValueField { get; }

    public FieldInfo SpecCostField { get; }

    public MethodInfo NetworkSyncDestroyedBodyPartMethod { get; }
    public MethodInfo NetworkSyncBodyHealthMethod { get; }

    private HealthReflection(
        Type closedHelperType,
        ConstructorInfo activeHealthControllerCtor,
        MethodInfo restoreBodyPartMethod,
        MethodInfo canApplyMethod,
        MethodInfo updateCacheMethod,
        MethodInfo medKitBodyPartPriorityGetter,
        FieldInfo playerField,
        FieldInfo bodyPartRestoredEventField,
        FieldInfo baseBodyStateDictField,
        FieldInfo baseHealHelperDictField,
        FieldInfo baseSkillManagerField,
        FieldInfo bodyPartStateIsDestroyedField,
        FieldInfo bodyPartStateHealthField,
        FieldInfo helperBodyPartField,
        FieldInfo helperBodyStateField,
        FieldInfo helperEffectsToHealField,
        FieldInfo helperSpecsCacheField,
        MethodInfo helperCanBeHealedSetter,
        PropertyInfo healthEffectsDamageEffectsProperty,
        FieldInfo medKitItemField,
        FieldInfo skillSurgeryReducePenaltyField,
        FieldInfo skillBuffValueField,
        FieldInfo specCostField,
        MethodInfo networkSyncDestroyedBodyPartMethod,
        MethodInfo networkSyncBodyHealthMethod)
    {
        ClosedHelperType = closedHelperType;
        ActiveHealthControllerCtor = activeHealthControllerCtor;
        RestoreBodyPartMethod = restoreBodyPartMethod;
        CanApplyMethod = canApplyMethod;
        UpdateCacheMethod = updateCacheMethod;
        MedKitBodyPartPriorityGetter = medKitBodyPartPriorityGetter;
        PlayerField = playerField;
        BodyPartRestoredEventField = bodyPartRestoredEventField;
        BaseBodyStateDictField = baseBodyStateDictField;
        BaseHealHelperDictField = baseHealHelperDictField;
        BaseSkillManagerField = baseSkillManagerField;
        BodyPartStateIsDestroyedField = bodyPartStateIsDestroyedField;
        BodyPartStateHealthField = bodyPartStateHealthField;
        HelperBodyPartField = helperBodyPartField;
        HelperBodyStateField = helperBodyStateField;
        HelperEffectsToHealField = helperEffectsToHealField;
        HelperSpecsCacheField = helperSpecsCacheField;
        HelperCanBeHealedSetter = helperCanBeHealedSetter;
        HealthEffectsDamageEffectsProperty = healthEffectsDamageEffectsProperty;
        MedKitItemField = medKitItemField;
        SkillSurgeryReducePenaltyField = skillSurgeryReducePenaltyField;
        SkillBuffValueField = skillBuffValueField;
        SpecCostField = specCostField;
        NetworkSyncDestroyedBodyPartMethod = networkSyncDestroyedBodyPartMethod;
        NetworkSyncBodyHealthMethod = networkSyncBodyHealthMethod;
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

        ConstructorInfo[] ahcCtors = ahcType
            .GetConstructors(AnyInstance)
            .Where(c =>
            {
                ParameterInfo[] p = c.GetParameters();
                return p.Length == 4 && p[0].ParameterType == typeof(Player) && p[3].ParameterType == typeof(SkillManager);
            })
            .ToArray();
        ConstructorInfo? ahcCtor = ahcCtors.Length == 1 ? ahcCtors[0] : null;
        if (ahcCtor == null)
        {
            log.LogError("Failed to resolve unique ActiveHealthController(Player, ..., SkillManager) constructor.");
            return false;
        }

        MethodInfo? restoreBodyPartMethod = AccessTools.Method(
            ahcType,
            nameof(ActiveHealthController.RestoreBodyPart),
            new[] { typeof(EBodyPart), typeof(float) });
        if (restoreBodyPartMethod == null)
        {
            log.LogError("Failed to resolve ActiveHealthController.RestoreBodyPart(EBodyPart, float).");
            return false;
        }

        Type? openBodyPartStateType = baseType.GetNestedType("BodyPartState", BindingFlags.Public | BindingFlags.NonPublic);
        if (openBodyPartStateType == null)
        {
            log.LogError("Failed to resolve nested BodyPartState type on base health controller.");
            return false;
        }

        Type closedBodyPartStateType = CloseNestedGeneric(openBodyPartStateType, baseGenericArgs);

        Type? openHelperType = baseType
            .GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(t =>
                t.GetMethod("CanApply", AnyInstance) != null &&
                t.GetMethod("UpdateCache", AnyInstance) != null);
        if (openHelperType == null)
        {
            log.LogError("Failed to resolve nested BodyPartHealHelper type on base health controller.");
            return false;
        }

        Type closedHelperType = CloseNestedGeneric(openHelperType, baseGenericArgs);

        MethodInfo? canApplyMethod = AccessTools.Method(
            closedHelperType,
            "CanApply",
            new[] { typeof(HealthEffectsComponent), typeof(MedKitComponent) });
        MethodInfo? updateCacheMethod = AccessTools.Method(
            closedHelperType,
            "UpdateCache",
            new[] { typeof(HealthEffectsComponent), typeof(MedKitComponent) });
        if (canApplyMethod == null || updateCacheMethod == null)
        {
            log.LogError("Failed to resolve BodyPartHealHelper.CanApply or UpdateCache(HealthEffectsComponent, MedKitComponent).");
            return false;
        }

        MethodInfo? medKitBodyPartPriorityGetter = AccessTools.PropertyGetter(
            typeof(MedKitComponent),
            nameof(MedKitComponent.BodyPartPriority));
        if (medKitBodyPartPriorityGetter == null)
        {
            log.LogError("Failed to resolve MedKitComponent.BodyPartPriority getter.");
            return false;
        }

        FieldInfo? playerField = AccessTools.Field(ahcType, "Player");
        FieldInfo? restoredEventField = AccessTools.Field(ahcType, nameof(ActiveHealthController.BodyPartRestoredEvent));

        Type expectedBodyStateDictType = typeof(Dictionary<,>).MakeGenericType(typeof(EBodyPart), closedBodyPartStateType);
        Type expectedHealHelperDictType = typeof(Dictionary<,>).MakeGenericType(typeof(EBodyPart), closedHelperType);
        FieldInfo? baseBodyStateDictField = FindUniqueFieldByType(baseType, expectedBodyStateDictType);
        FieldInfo? baseHealHelperDictField = FindUniqueFieldByType(baseType, expectedHealHelperDictType);
        FieldInfo? baseSkillManagerField = FindUniqueFieldByType(baseType, typeof(SkillManager));

        FieldInfo? stateIsDestroyedField = AccessTools.Field(closedBodyPartStateType, "IsDestroyed");
        FieldInfo? stateHealthField = AccessTools.Field(closedBodyPartStateType, "Health");

        FieldInfo? helperBodyPartField = AccessTools.Field(closedHelperType, "BodyPart");
        FieldInfo? helperBodyStateField = FindUniqueFieldByType(closedHelperType, closedBodyPartStateType);
        FieldInfo? helperEffectsToHealField = FindUniqueFieldByType(closedHelperType, typeof(List<EDamageEffectType>));

        FieldInfo[] specsCacheMatches = closedHelperType
            .GetFields(AnyInstance)
            .Where(f =>
                f.FieldType.IsGenericType &&
                f.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>) &&
                f.FieldType.GetGenericArguments()[0] == typeof(EDamageEffectType))
            .ToArray();
        FieldInfo? helperSpecsCacheField = specsCacheMatches.Length == 1 ? specsCacheMatches[0] : null;

        PropertyInfo? canBeHealedProp = closedHelperType.GetProperty("CanBeHealed", AnyInstance);
        MethodInfo? canBeHealedSetter = canBeHealedProp?.GetSetMethod(nonPublic: true);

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
        FieldInfo? skillBuffValueField = skillSurgeryReducePenaltyField != null
            ? AccessTools.Field(skillSurgeryReducePenaltyField.FieldType, "Value")
            : null;
        if (skillBuffValueField != null && skillBuffValueField.FieldType != typeof(float))
        {
            skillBuffValueField = null;
        }

        Type? specType = helperSpecsCacheField?.FieldType.GetGenericArguments()[1];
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
            baseHealHelperDictField == null ||
            baseSkillManagerField == null ||
            stateIsDestroyedField == null ||
            stateHealthField == null ||
            helperBodyPartField == null ||
            helperBodyStateField == null ||
            helperEffectsToHealField == null ||
            helperSpecsCacheField == null ||
            canBeHealedSetter == null ||
            healthEffectsDamageEffectsProp == null ||
            medKitItemField == null ||
            skillSurgeryReducePenaltyField == null ||
            skillBuffValueField == null ||
            specCostField == null ||
            syncDestroyedMethod == null ||
            syncBodyHealthMethod == null)
        {
            log.LogError(
                $"VitalSurgery reflection incomplete: " +
                $"Player={playerField != null}, RestoredEvent={restoredEventField != null}, " +
                $"BodyStateDict={baseBodyStateDictField != null}, HealHelperDict={baseHealHelperDictField != null}, " +
                $"SkillManager={baseSkillManagerField != null}, IsDestroyed={stateIsDestroyedField != null}, " +
                $"Health={stateHealthField != null}, HelperBodyPart={helperBodyPartField != null}, " +
                $"HelperBodyState={helperBodyStateField != null}, EffectsToHeal={helperEffectsToHealField != null}, " +
                $"SpecsCache={helperSpecsCacheField != null}, CanBeHealedSetter={canBeHealedSetter != null}, " +
                $"DamageEffectsProp={healthEffectsDamageEffectsProp != null}, " +
                $"MedKitItem={medKitItemField != null}, " +
                $"SurgeryReducePenalty={skillSurgeryReducePenaltyField != null}, SkillBuffValue={skillBuffValueField != null}, " +
                $"SpecCost={specCostField != null}, SyncDestroyed={syncDestroyedMethod != null}, " +
                $"SyncBodyHealth={syncBodyHealthMethod != null}.");
            return false;
        }

        resolved = new HealthReflection(
            closedHelperType,
            ahcCtor,
            restoreBodyPartMethod,
            canApplyMethod,
            updateCacheMethod,
            medKitBodyPartPriorityGetter,
            playerField,
            restoredEventField,
            baseBodyStateDictField,
            baseHealHelperDictField,
            baseSkillManagerField,
            stateIsDestroyedField,
            stateHealthField,
            helperBodyPartField,
            helperBodyStateField,
            helperEffectsToHealField,
            helperSpecsCacheField,
            canBeHealedSetter,
            healthEffectsDamageEffectsProp,
            medKitItemField,
            skillSurgeryReducePenaltyField,
            skillBuffValueField,
            specCostField,
            syncDestroyedMethod,
            syncBodyHealthMethod);
        return true;
    }

    public void RegisterHelpersForController(ActiveHealthController controller)
    {
        if (BaseHealHelperDictField.GetValue(controller) is not IDictionary helperDict)
        {
            return;
        }

        foreach (object? helper in helperDict.Values)
        {
            if (helper != null && helper.GetType() == ClosedHelperType)
            {
                _helperOwners.Remove(helper);
                _helperOwners.Add(helper, controller);
            }
        }
    }

    public bool TryGetHelperOwner(object helper, out ActiveHealthController? owner)
    {
        return _helperOwners.TryGetValue(helper, out owner);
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

        // Read-only startup inspection of RestoreBodyPart's direct calls (never modifies IL).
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
