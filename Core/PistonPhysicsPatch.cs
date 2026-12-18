using System;
using HarmonyLib;

namespace PistonBlockMod.Core
{
    // UCH's CharacterRaycaster queries the Placeable below a character's feet.
    // The piston and its honey-attached load expose their controller's native
    // BaseMotion modifier through these two Placeable accessors.
    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifiers))]
    internal static class PistonGetPhysicsModifiersPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            AddPistonMotion(__instance, ref __result);
        }

        internal static void AddPistonMotion(Placeable placeable, ref PhysicsModifier[] result)
        {
            if (placeable == null)
                return;

            // Honey-attached blocks are parented under the piston while moving.
            PistonController controller = placeable.GetComponentInParent<PistonController>();
            if (controller == null)
                return;

            PhysicsModifier motion = controller.GetPlatformMotionModifier();
            if (motion == null)
                return;

            if (result == null || result.Length == 0)
            {
                result = controller.GetPlatformMotionModifiers();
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

    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifier))]
    internal static class PistonGetPhysicsModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            PistonGetPhysicsModifiersPatch.AddPistonMotion(__instance, ref __result);
        }
    }
}
