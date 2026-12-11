﻿using BepInEx;
using CustomBlocks.Core;
using PistonBlockMod.Blocks;

namespace PistonBlockMod
{
    [BepInPlugin("com.biba.pistonblock", "Piston Block Mod", "1.1.0")]
    [BepInDependency("CustomBlocks", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            CustomBlockRegistry.Register<PistonBlock>();
            CustomBlockRegistry.Register<TriggerPistonBlock>();
            Logger.LogInfo("Piston Block Mod (Piston + TriggerPiston) загружен!");
        }
    }
}
