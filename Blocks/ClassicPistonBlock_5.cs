using UnityEngine;

namespace PistonBlockMod.Blocks
{
    /// <summary>
    /// Five-cell sticky classic piston. The original ClassicPistonBlock keeps
    /// its one-cell stroke; this variant uses the same head and honey behavior
    /// with a continuous ease-in/ease-out stroke.
    /// </summary>
    public class ClassicPistonBlock_5 : ClassicPistonBlock
    {
        protected override float StrokeDistance => 5f;
        protected override bool UseEaseInOut => true;
        protected override bool CanCarryIndependentMobileGroups => true;
    }
}
