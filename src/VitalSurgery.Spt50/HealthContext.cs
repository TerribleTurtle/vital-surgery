using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using JsonType;
using ActiveHealHelper = EFT.HealthSystem.BaseHealthController<EFT.HealthSystem.ActiveHealthController.Effect>.BodyPartHealHelper;

namespace VitalSurgery.Spt50;

/// <summary>
/// Tracks native IL2CPP BodyPartHealHelper -> ActiveHealthController ownership and shared
/// health queries without managed reflection or stale-pointer aliasing across raids.
/// </summary>
internal static class HealthContext
{
    private static readonly object Sync = new();
    private static readonly Dictionary<nint, ActiveHealthController> HelperOwners = new();

    private static nint _expectedHelperClassPtr;

    public static void Initialize()
    {
        EnsureExpectedHelperClassInitialized();
    }

    public static void Clear()
    {
        lock (Sync)
        {
            HelperOwners.Clear();
        }
    }

    public static bool IsActiveHealthHelper(Il2CppObjectBase? helper)
    {
        if (helper == null || helper.WasCollected || helper.Pointer == IntPtr.Zero)
        {
            return false;
        }

        nint expectedClass = EnsureExpectedHelperClassInitialized();
        return expectedClass != IntPtr.Zero && helper.ObjectClass == expectedClass;
    }

    public static void RegisterHelpersForController(ActiveHealthController controller)
    {
        if (controller == null || controller.WasCollected || controller.Pointer == IntPtr.Zero)
        {
            return;
        }

        Il2CppSystem.Collections.Generic.List<ActiveHealHelper>? helpers = controller._bodyPartHelpers;
        if (helpers == null)
        {
            return;
        }

        lock (Sync)
        {
            PruneStaleOwnersLocked();

            int count = helpers.Count;
            for (int i = 0; i < count; i++)
            {
                ActiveHealHelper? helper = helpers[i];
                if (helper != null && helper.Pointer != IntPtr.Zero && IsActiveHealthHelper(helper))
                {
                    HelperOwners[helper.Pointer] = controller;
                }
            }
        }
    }

    public static bool TryGetHelperOwner(
        ActiveHealHelper helper,
        EBodyPart bodyPart,
        out ActiveHealthController? owner)
    {
        owner = null;
        if (helper == null || helper.WasCollected || helper.Pointer == IntPtr.Zero)
        {
            return false;
        }

        ActiveHealthController? candidate;
        lock (Sync)
        {
            if (!HelperOwners.TryGetValue(helper.Pointer, out candidate))
            {
                return false;
            }
        }

        if (!IsLiveOwnerForHelper(candidate, helper.Pointer, bodyPart))
        {
            lock (Sync)
            {
                if (HelperOwners.TryGetValue(helper.Pointer, out ActiveHealthController? current) &&
                    ReferenceEquals(current, candidate))
                {
                    HelperOwners.Remove(helper.Pointer);
                }
            }

            return false;
        }

        owner = candidate;
        return true;
    }

    public static bool IsAiController(ActiveHealthController controller)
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

    private static nint EnsureExpectedHelperClassInitialized()
    {
        nint ptr = _expectedHelperClassPtr;
        if (ptr != IntPtr.Zero)
        {
            return ptr;
        }

        RuntimeHelpers.RunClassConstructor(typeof(ActiveHealHelper).TypeHandle);
        ptr = Il2CppClassPointerStore<ActiveHealHelper>.NativeClassPtr;
        _expectedHelperClassPtr = ptr;
        return ptr;
    }

    private static bool IsLiveOwnerForHelper(
        ActiveHealthController? candidate,
        nint helperPointer,
        EBodyPart bodyPart)
    {
        if (candidate == null || candidate.WasCollected || candidate.Pointer == IntPtr.Zero)
        {
            return false;
        }

        Player? player = candidate.Player;
        if (player == null)
        {
            return false;
        }

        Il2CppSystem.Collections.Generic.Dictionary<EBodyPart, ActiveHealHelper>? helperIndex =
            candidate._bodyPartHelpersIndex;
        if (helperIndex == null || !helperIndex.ContainsKey(bodyPart))
        {
            return false;
        }

        ActiveHealHelper? registered = helperIndex[bodyPart];
        return registered != null && registered.Pointer == helperPointer;
    }

    private static void PruneStaleOwnersLocked()
    {
        if (HelperOwners.Count == 0)
        {
            return;
        }

        List<nint>? staleKeys = null;
        foreach (KeyValuePair<nint, ActiveHealthController> pair in HelperOwners)
        {
            ActiveHealthController owner = pair.Value;
            if (owner == null || owner.WasCollected || owner.Pointer == IntPtr.Zero || owner.Player == null)
            {
                staleKeys ??= new List<nint>();
                staleKeys.Add(pair.Key);
            }
        }

        if (staleKeys == null)
        {
            return;
        }

        for (int i = 0; i < staleKeys.Count; i++)
        {
            HelperOwners.Remove(staleKeys[i]);
        }
    }
}
