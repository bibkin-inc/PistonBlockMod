using CustomBlocks.Core;
using PistonBlockMod.Core;
using UnityEngine;

namespace PistonBlockMod.Blocks
{
    public class PistonBlock : CustomBlock
    {
        public override int BasedId => 0;
        public override string BasePlaceableName => "01_1x1 Box";
        public override string BasePickableBlockName => "01_1x1 Box_Pick";
        public override Rect SpriteRect => new Rect(0, 0, 100, 100);
        public override Vector2 SpritePivot => new Vector2(0.5f, 0.5f);

        public const short NetActionToggle = 1;

        protected virtual bool ReactToProjectiles => false;

        public override void FixSprite(Transform sprite_holder)
        {
            if (sprite_holder != null && sprite != null)
            {
                var sr = sprite_holder.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.sprite = sprite;
                }
            }
        }

        public override Placeable CreatePlaceablePrefab()
        {
            Placeable placeable = base.CreatePlaceablePrefab();
            placeable.alwaysMovingSpriteLayer = true;
            placeable.attachableWithGlue = true;

            // The prefab must carry the concrete block type that was registered
            // (PistonBlock or TriggerPistonBlock), not always the base type.
            var pb = (PistonBlock)placeable.gameObject.AddComponent(GetType());
            pb.alwaysMovingSpriteLayer = true;
            pb.attachableWithGlue = true;

            var sr = placeable.transform.Find("Sprite")?.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sortingLayerName = "MovingBlocks";
                sr.sortingOrder = -2;
            }

            var controller = placeable.gameObject.AddComponent<PistonController>();
            controller.reactToProjectiles = ReactToProjectiles;

            return placeable;
        }

        public override void OnPlace(Placeable placeable, int playerNumber, bool sendEvent, bool force = false)
        {
            base.OnPlace(placeable, playerNumber, sendEvent, force);
            placeable.attachableWithGlue = true;

            if (placeable == RealPlaceable)
            {
                GetComponent<PistonController>()?.OnBlockPlaced(placeable);
            }
        }

        public override void OnNetworkEvent(MsgCustomBlockEvent e)
        {
            if (e.Action == NetActionToggle)
            {
                GetComponent<PistonController>()?.ExecuteToggle();
            }
        }
    }
}