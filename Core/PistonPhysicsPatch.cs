using System;
using HarmonyLib;

namespace PistonBlockMod.Core
{
    // CharacterRaycaster asks the vanilla Placeable component underneath the
    // character for physics modifiers. The custom block component is a second
    // Placeable on the same GameObject, so expose its controller's BaseMotion
    // through the actual Placeable instance the game queries.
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

            // Attached/glued blocks are reparented under the moving piston.
            // Walking up the hierarchy gives them the same platform velocity,
            // so a player standing on the transported load is carried too.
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

            if (result != null)
            {
                for (int i = 0; i < result.Length; i++)
                {
                    if (result[i] != null && result[i].Source == motion.Source)
                    {
                        result[i] = motion;
                        return;
                    }
                }
            }

            int oldLength = result == null ? 0 : result.Length;
            Array.Resize(ref result, oldLength + 1);
            result[oldLength] = motion;
        }
    }

    // Placeable.IsMobileBlock uses the singular accessor. Returning the same
    // modifier there keeps the piston classified like vanilla moving blocks.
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
