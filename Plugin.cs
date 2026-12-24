using BepInEx;
using CustomBlocks.Core;
using HarmonyLib;
using PistonBlockMod.Blocks;

namespace PistonBlockMod
{
    [BepInPlugin("com.biba.pistonblock", "Piston Block Mod", "1.2.9")]
    [BepInDependency("CustomBlocks", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            new Harmony("com.biba.pistonblock").PatchAll();

            CustomBlockRegistry.Register<PistonBlock>();
            CustomBlockRegistry.Register<TriggerPistonBlock>();
            CustomBlockRegistry.Register<ClassicPistonBlock>();
            CustomBlockRegistry.Register<ClassicPistonBlock_2>();
            Logger.LogInfo("Piston Block Mod (Piston, TriggerPiston, ClassicPiston, ClassicPistonBlock_2) loaded.");
        }
    }
}
