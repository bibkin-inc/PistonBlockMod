using System;
using HarmonyLib;

namespace PistonBlockMod.Core
{
    // UCH's CharacterRaycaster reads BaseMotion from the Placeable under the
    // player's feet. Expose the custom piston motion through the same API used
    // by vanilla MovingPlatform.
    internal static class PistonPhysicsPatchHelper
    {
        internal static void AddMotion(Placeable placeable, ref PhysicsModifier[] result, bool mobileClassification)
        {
            if (placeable == null)
                return;

            PhysicsModifier motion = null;
            // Follow UCH's actual ParentPiece hierarchy instead of Unity Transform
            // ancestry. A five-cell piston may temporarily parent another mobile
            // group's root Transform under its base without changing ParentPiece;
            // GetComponentInParent would then incorrectly borrow the host piston
            // controller and hide the carried piston's own mobile classification.
            ClassicPistonController classic = FindClassicController(placeable);
            PistonController platform = null;

            if (classic != null)
            {
                bool shouldAdd = mobileClassification
                    ? classic.IsMobileRootSurface(placeable)
                    : classic.IsMovingSurface(placeable);

                if (shouldAdd)
                    motion = classic.GetPlatformMotionModifier();

                // A child Placeable already inherits its parent's motion through
                // vanilla GetPhysicsModifiers(). Do not add the same piston as
                // another mobile source to every node in its AttachmentGroup.
                if (motion == null)
                    return;
            }
            else
            {
                platform = FindPlatformController(placeable);
                if (platform != null)
                    motion = platform.GetPlatformMotionModifier();
            }

            if (motion == null)
                return;

            if (result == null || result.Length == 0)
            {
                if (classic != null)
                    result = classic.GetPlatformMotionModifiers();
                else
                    result = platform != null ? platform.GetPlatformMotionModifiers() : new[] { motion };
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

        private static ClassicPistonController FindClassicController(Placeable placeable)
        {
            Placeable current = placeable;
            int safety = 0;
            while (current != null && safety++ < 256)
            {
                ClassicPistonController controller = current.GetComponent<ClassicPistonController>();
                if (controller != null)
                    return controller;
                current = current.ParentPiece;
            }
            return null;
        }

        private static PistonController FindPlatformController(Placeable placeable)
        {
            Placeable current = placeable;
            int safety = 0;
            while (current != null && safety++ < 256)
            {
                PistonController controller = current.GetComponent<PistonController>();
                if (controller != null)
                    return controller;
                current = current.ParentPiece;
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifiers))]
    internal static class PistonGetPhysicsModifiersPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            // Plural query is used for surface/player motion. Attached pieces
            // inherit from their parent; a nested piston base also contributes
            // its own head motion without becoming another AttachmentGroup root.
            PistonPhysicsPatchHelper.AddMotion(__instance, ref __result, mobileClassification: false);
        }
    }

    [HarmonyPatch(typeof(Placeable), nameof(Placeable.GetPhysicsModifier))]
    internal static class PistonGetPhysicsModifierPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Placeable __instance, ref PhysicsModifier[] __result)
        {
            // Singular query is used by Placeable.IsMobileBlock. Only the
            // AttachmentGroup TopParent should report the piston as mobile.
            PistonPhysicsPatchHelper.AddMotion(__instance, ref __result, mobileClassification: true);
        }
    }
}
