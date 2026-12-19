using System;
using HarmonyLib;

namespace PistonBlockMod.Core
{
    // UCH's CharacterRaycaster reads BaseMotion from the Placeable under the
    // player's feet. Expose the custom piston motion through the same API used
    // by vanilla MovingPlatform.
    internal static class PistonPhysicsPatchHelper
    {
        internal static void AddMotion(Placeable placeable, ref PhysicsModifier[] result)
        {
            if (placeable == null)
                return;

            PhysicsModifier motion = null;

            ClassicPistonController classic = placeable.GetComponentInParent<ClassicPistonController>();
            if (classic != null && classic.IsMovingSurface(placeable))
                motion = classic.GetPlatformMotionModifier();

            if (motion == null)
            {
                PistonController platform = placeable.GetComponentInParent<PistonController>();
                if (platform != null)
                    motion = platform.GetPlatformMotionModifier();
            }

            if (motion == null)
                return;

            if (result == null || result.Length == 0)
            {
                if (classic != null && classic.IsMovingSurface(placeable))
                    result = classic.GetPlatformMotionModifiers();
                else
                {
                    PistonController platform = placeable.GetComponentInParent<PistonController>();
                    result = platform != null ? platform.GetPlatformMotionModifiers() : new[] { motion };
                }
                return;
            }

            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] != null && result[i].Source == motion.Source)
                {
                    result[i] = motion;
                    return;
                }
            }

            int oldLength = result.Length;
            Array.Resize(ref result, oldLength + 1);
            result[oldLength] = motion;
        }
    }

    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifiers))]
    internal static class PistonGetPhysicsModifiersPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            PistonPhysicsPatchHelper.AddMotion(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifier))]
    internal static class PistonGetPhysicsModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            PistonPhysicsPatchHelper.AddMotion(__instance, ref __result);
        }
    }
}
