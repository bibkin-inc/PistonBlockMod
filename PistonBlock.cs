using CustomBlocks.Core;
using UnityEngine;

namespace PistonBlockMod
{
    public class PistonBlock : CustomBlock
    {
        public override int BasedId => 0;
        public override string BasePlaceableName => "01_1x1 Box";
        public override string BasePickableBlockName => "01_1x1 Box_Pick";
        public override Rect SpriteRect => new Rect(0, 0, 100, 100);
        public override Vector2 SpritePivot => new Vector2(0.5f, 0.5f);

        public const short NetActionToggle = 1;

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

            var pb = placeable.gameObject.AddComponent<PistonBlock>();
            pb.alwaysMovingSpriteLayer = true;
            pb.attachableWithGlue = true;

            // Ставим слой MovingBlocks и занижаем sortingOrder, чтобы мёд (HoneyPiece)
            // всегда отрисовывался ПОВЕРХ поршня, а не под ним
            var sr = placeable.transform.Find("Sprite")?.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sortingLayerName = "MovingBlocks";
                sr.sortingOrder = -2;
            }

            placeable.gameObject.AddComponent<PistonController>();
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
