using System.Collections.Generic;
using CustomBlocks.Core;
using PistonBlockMod.Core;
using UnityEngine;

namespace PistonBlockMod.Blocks
{
    /// <summary>
    /// A fixed-base piston. The base is the only Placeable; the moving head and
    /// rod are ordinary child GameObjects owned by the base.
    /// </summary>
    public class ClassicPistonBlock : CustomBlock
    {
        private static Sprite bodySprite;
        private static readonly Dictionary<string, Sprite> headSprites = new Dictionary<string, Sprite>();
        private static Sprite rodSprite;

        // Variant hook: the original ClassicPiston remains sticky. The _2 test
        // block overrides this and uses a non-sticky metal face sprite.
        protected virtual bool HasStickyHead => true;
        protected virtual string HeadSpriteAssetName => "ClassicPistonHead.png";
        protected virtual float StrokeDistance => 1f;
        protected virtual bool UseEaseInOut => false;
        // Only the five-cell variant is allowed to temporarily carry a separate
        // mobile AttachmentGroup without merging it into this piston's group.
        protected virtual bool CanCarryIndependentMobileGroups => false;

        public override int BasedId => 0;
        public override string BasePlaceableName => "01_1x1 Box";
        public override string BasePickableBlockName => "01_1x1 Box_Pick";
        public override Rect SpriteRect => new Rect(0, 0, 100, 100);
        public override Vector2 SpritePivot => new Vector2(0.5f, 0.5f);

        public override void FixSprite(Transform spriteHolder)
        {
            if (spriteHolder == null)
                return;

            SpriteRenderer renderer = spriteHolder.GetComponent<SpriteRenderer>();
            if (renderer != null)
                renderer.sprite = GetBodySprite();
        }

        public override Placeable CreatePlaceablePrefab()
        {
            Placeable basePlaceable = base.CreatePlaceablePrefab();
            basePlaceable.attachableWithGlue = true;
            basePlaceable.alwaysMovingSpriteLayer = false;

            Rigidbody2D baseBody = basePlaceable.GetComponent<Rigidbody2D>();
            if (baseBody == null)
                baseBody = basePlaceable.gameObject.AddComponent<Rigidbody2D>();
            baseBody.bodyType = RigidbodyType2D.Kinematic;
            baseBody.gravityScale = 0f;
            baseBody.freezeRotation = true;

            ClassicPistonBlock block = (ClassicPistonBlock)basePlaceable.gameObject.AddComponent(GetType());

            SpriteRenderer bodyRenderer = basePlaceable.transform.Find("Sprite")?.GetComponent<SpriteRenderer>();
            if (bodyRenderer != null)
            {
                bodyRenderer.sprite = GetBodySprite();
                bodyRenderer.sortingOrder = -2;
            }

            // IMPORTANT: the head is NOT a Placeable. It must not have its own
            // Placeable, PlaceableMetadata, network ID or entry in AllPlaceables.
            // Its collider belongs to this visual assembly and its Rigidbody2D
            // only supplies independent kinematic motion for the head.
            GameObject head = new GameObject("ClassicPistonHead");
            head.layer = basePlaceable.gameObject.layer;
            head.hideFlags = HideFlags.HideAndDontSave;
            head.transform.SetParent(basePlaceable.transform, false);
            head.transform.localPosition = Vector3.up * 0.34f;
            head.transform.localRotation = Quaternion.identity;
            head.transform.localScale = Vector3.one;

            SpriteRenderer headRenderer = head.AddComponent<SpriteRenderer>();
            headRenderer.sprite = GetHeadSprite();
            headRenderer.sortingLayerName = "MovingBlocks";
            headRenderer.sortingOrder = 2;

            BoxCollider2D headCollider = head.AddComponent<BoxCollider2D>();
            headCollider.size = new Vector2(0.82f, 0.32f);
            headCollider.offset = Vector2.zero;
            headCollider.isTrigger = false;

            Rigidbody2D headBody = head.AddComponent<Rigidbody2D>();
            headBody.bodyType = RigidbodyType2D.Kinematic;
            headBody.gravityScale = 0f;
            headBody.freezeRotation = true;
            headBody.useFullKinematicContacts = true;
            headBody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            headBody.interpolation = RigidbodyInterpolation2D.Interpolate;

            GameObject rod = new GameObject("ClassicPistonRod");
            rod.layer = basePlaceable.gameObject.layer;
            rod.hideFlags = HideFlags.HideAndDontSave;
            rod.transform.SetParent(basePlaceable.transform, false);
            rod.transform.localPosition = new Vector3(0f, 0.5f, 0f);

            SpriteRenderer rodRenderer = rod.AddComponent<SpriteRenderer>();
            rodRenderer.sprite = GetRodSprite();
            rodRenderer.sortingLayerName = "MovingBlocks";
            rodRenderer.sortingOrder = 0;

            ClassicPistonController controller = basePlaceable.gameObject.AddComponent<ClassicPistonController>();
            controller.moveDistance = StrokeDistance;
            controller.moveSpeed = 6f;
            controller.useEaseInOut = UseEaseInOut;
            controller.cooldown = 0.25f;
            controller.reactToProjectiles = true;
            controller.stickyHeadEnabled = HasStickyHead;
            controller.allowIndependentMobileGroupCapture = CanCarryIndependentMobileGroups;

            block.attachableWithGlue = false;
            return basePlaceable;
        }

        public override void OnPlace(Placeable placeable, int playerNumber, bool sendEvent, bool force = false)
        {
            base.OnPlace(placeable, playerNumber, sendEvent, force);
            placeable.attachableWithGlue = true;

            if (placeable == RealPlaceable)
                GetComponent<ClassicPistonController>()?.OnBlockPlaced(placeable);
        }

        public override void OnNetworkEvent(MsgCustomBlockEvent e)
        {
            if (e.Action == PistonBlock.NetActionToggle)
                GetComponent<ClassicPistonController>()?.ExecuteToggle();
        }

        private Sprite GetBodySprite()
        {
            if (bodySprite == null)
                bodySprite = LoadSprite("ClassicPistonBlock.png");
            return bodySprite;
        }

        private Sprite GetHeadSprite()
        {
            if (headSprites.TryGetValue(HeadSpriteAssetName, out Sprite cached) && cached != null)
                return cached;

            Texture2D texture = CreateTexture(ReadAsset(HeadSpriteAssetName), HeadSpriteAssetName);
            Sprite created = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f
            );
            UnityEngine.Object.DontDestroyOnLoad(texture);
            UnityEngine.Object.DontDestroyOnLoad(created);
            headSprites[HeadSpriteAssetName] = created;
            return created;
        }

        private Sprite GetRodSprite()
        {
            if (rodSprite == null)
                rodSprite = LoadSprite("ClassicPistonRod.png");
            return rodSprite;
        }
    }
}
