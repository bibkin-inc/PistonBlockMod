using UnityEngine;

namespace PistonBlockMod.Blocks
{
    /// <summary>
    /// Diagnostic non-sticky variant of ClassicPistonBlock.
    /// It keeps the same base/head/rod and activation behavior, but does not
    /// automatically capture or pull blocks with the head. Use a vanilla 1x1
    /// block as an external contact cap and attach honey to that block/group
    /// before testing group pushing.
    /// </summary>
    public class ClassicPistonBlock_2 : ClassicPistonBlock
    {
        protected override bool HasStickyHead => false;
        protected override string HeadSpriteAssetName => "ClassicPistonHead_2.png";
    }
}
