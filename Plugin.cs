using BepInEx;
using CustomBlocks.Core;
using HarmonyLib;
using PistonBlockMod.Blocks;

namespace PistonBlockMod
{
    [BepInPlugin("com.biba.pistonblock", "Piston Block Mod", "1.3.4")]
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
            CustomBlockRegistry.Register<ClassicPistonBlock_5>();
            Logger.LogInfo("Piston Block Mod 1.3.4 (Piston, TriggerPiston, ClassicPiston, ClassicPistonBlock_2, ClassicPistonBlock_5) loaded.");
        }
    }
}
