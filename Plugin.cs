using BepInEx;
using HarmonyLib;
using CustomBlocks.Core;
using PistonBlockMod.Blocks;

namespace PistonBlockMod
{
    [BepInPlugin("com.biba.pistonblock", "Piston Block Mod", "1.1.1")]
    [BepInDependency("CustomBlocks", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            // Hook the game's Placeable physics API so CharacterRaycaster can
            // inherit the piston's motion just like it does for MovingPlatform.
            new Harmony("com.biba.pistonblock").PatchAll();

            CustomBlockRegistry.Register<PistonBlock>();
            CustomBlockRegistry.Register<TriggerPistonBlock>();
            Logger.LogInfo("Piston Block Mod (Piston + TriggerPiston) загружен!");
        }
    }
}
